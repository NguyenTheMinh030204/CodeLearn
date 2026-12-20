using CodeLearn.Api.Data;
using CodeLearn.Api.Modules.Notifications.DTOs;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Models;
using CodeLearn.Shared.Notifications;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Api.Modules.Notifications.Services;

public sealed class NotificationService(
    CodeLearnDbContext db,
    INotificationDispatcher dispatcher) : INotificationService
{
    public async Task<NotificationListResponse> GetMyNotificationsAsync(
        Guid userId,
        NotificationFilterQuery query,
        CancellationToken ct = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 200);

        var baseQuery = db.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == userId);

        var totalCount = await baseQuery.CountAsync(ct);
        var unreadCount = await baseQuery.CountAsync(n => !n.IsRead, ct);

        var filtered = baseQuery;
        if (!string.IsNullOrWhiteSpace(query.Category) && NotificationCategories.IsValid(query.Category))
        {
            var normalizedCategory = NotificationCategories.Normalize(query.Category);
            filtered = filtered.Where(n => n.Category == normalizedCategory);
        }

        if (query.IsRead.HasValue)
        {
            filtered = filtered.Where(n => n.IsRead == query.IsRead.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{query.Search.Trim()}%";
            filtered = filtered.Where(n =>
                EF.Functions.ILike(n.Title, pattern) ||
                EF.Functions.ILike(n.Summary, pattern));
        }

        var items = await filtered
            .OrderByDescending(n => n.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NotificationDto(
                n.Id,
                n.Category,
                n.Title,
                n.Summary,
                n.LinkUrl,
                n.IsRead,
                n.ReadAt,
                n.CreatedAt))
            .ToListAsync(ct);

        return new NotificationListResponse(items, unreadCount, totalCount);
    }

    public async Task<UnreadCountResponse> GetUnreadCountAsync(Guid userId, CancellationToken ct = default)
    {
        var count = await db.Notifications
            .AsNoTracking()
            .CountAsync(n => n.UserId == userId && !n.IsRead, ct);

        return new UnreadCountResponse(count);
    }

    public async Task MarkAsReadAsync(Guid userId, Guid notificationId, CancellationToken ct = default)
    {
        var notification = await db.Notifications
            .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy thông báo.", "NOTIFICATION_NOT_FOUND");

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task MarkAsUnreadAsync(Guid userId, Guid notificationId, CancellationToken ct = default)
    {
        var notification = await db.Notifications
            .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy thông báo.", "NOTIFICATION_NOT_FOUND");

        if (notification.IsRead)
        {
            notification.IsRead = false;
            notification.ReadAt = null;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task MarkAllAsReadAsync(Guid userId, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        await db.Notifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ExecuteUpdateAsync(
                s => s.SetProperty(n => n.IsRead, true)
                      .SetProperty(n => n.ReadAt, now),
                ct);
    }

    public async Task DeleteAsync(Guid userId, Guid notificationId, CancellationToken ct = default)
    {
        var deleted = await db.Notifications
            .Where(n => n.Id == notificationId && n.UserId == userId)
            .ExecuteDeleteAsync(ct);

        if (deleted == 0)
        {
            throw new NotFoundException("Không tìm thấy thông báo.", "NOTIFICATION_NOT_FOUND");
        }
    }

    public async Task<AdminBroadcastNotificationResponse> BroadcastAsync(
        AdminBroadcastNotificationRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            throw new AppException("Tiêu đề thông báo không được để trống.", 400, "VALIDATION_ERROR");
        }

        if (string.IsNullOrWhiteSpace(request.Summary))
        {
            throw new AppException("Nội dung thông báo không được để trống.", 400, "VALIDATION_ERROR");
        }

        var category = string.IsNullOrWhiteSpace(request.Category)
            ? NotificationCategories.System
            : NotificationCategories.IsValid(request.Category)
                ? NotificationCategories.Normalize(request.Category)
                : throw new AppException("Danh mục thông báo không hợp lệ.", 400, "VALIDATION_ERROR");

        var linkUrl = ValidateRelativeLinkUrl(request.To);

        List<Guid> targetUserIds;
        if (request.UserIds is { Count: > 0 })
        {
            var requestedIds = request.UserIds.Distinct().ToList();
            targetUserIds = await db.Users
                .AsNoTracking()
                .Where(u => requestedIds.Contains(u.Id) && !u.IsLocked)
                .Select(u => u.Id)
                .ToListAsync(ct);
        }
        else
        {
            targetUserIds = await db.Users
                .AsNoTracking()
                .Where(u => u.Role == "Client" && !u.IsLocked)
                .Select(u => u.Id)
                .ToListAsync(ct);
        }

        if (targetUserIds.Count == 0)
        {
            return new AdminBroadcastNotificationResponse(0);
        }

        var messages = targetUserIds.Select(uid => new NotificationMessage(
            uid,
            category,
            request.Title.Trim(),
            request.Summary.Trim(),
            linkUrl));

        await dispatcher.DispatchManyAsync(messages, ct);
        return new AdminBroadcastNotificationResponse(targetUserIds.Count);
    }

    public async Task<PaginatedResult<AdminNotificationItemDto>> GetAdminNotificationsAsync(
        AdminNotificationFilterQuery query,
        CancellationToken ct = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var joined = from n in db.Notifications.AsNoTracking()
                     join u in db.Users.AsNoTracking() on n.UserId equals u.Id into userGroup
                     from u in userGroup.DefaultIfEmpty()
                     select new
                     {
                         n.Id,
                         n.UserId,
                         RecipientName = u != null ? u.FullName : "Người dùng đã xóa",
                         RecipientEmail = u != null ? u.Email : string.Empty,
                         n.Category,
                         n.Title,
                         n.Summary,
                         n.LinkUrl,
                         n.IsRead,
                         n.ReadAt,
                         n.CreatedAt
                     };

        if (!string.IsNullOrWhiteSpace(query.Category) && NotificationCategories.IsValid(query.Category))
        {
            var normalizedCategory = NotificationCategories.Normalize(query.Category);
            joined = joined.Where(x => x.Category == normalizedCategory);
        }

        if (query.IsRead.HasValue)
        {
            joined = joined.Where(x => x.IsRead == query.IsRead.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{query.Search.Trim()}%";
            joined = joined.Where(x =>
                EF.Functions.ILike(x.Title, pattern) ||
                EF.Functions.ILike(x.Summary, pattern) ||
                EF.Functions.ILike(x.RecipientName, pattern) ||
                EF.Functions.ILike(x.RecipientEmail, pattern));
        }

        var total = await joined.CountAsync(ct);

        var items = await joined
            .OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new AdminNotificationItemDto(
                x.Id,
                x.UserId,
                x.RecipientName,
                x.RecipientEmail,
                x.Category,
                x.Title,
                x.Summary,
                x.LinkUrl,
                x.IsRead,
                x.ReadAt,
                x.CreatedAt))
            .ToListAsync(ct);

        return PaginatedResult<AdminNotificationItemDto>.Create(items, total, page, pageSize);
    }

    public async Task DeleteAdminNotificationAsync(Guid notificationId, CancellationToken ct = default)
    {
        var deleted = await db.Notifications
            .Where(n => n.Id == notificationId)
            .ExecuteDeleteAsync(ct);

        if (deleted == 0)
        {
            throw new NotFoundException("Không tìm thấy thông báo.", "NOTIFICATION_NOT_FOUND");
        }
    }

    internal static string? ValidateRelativeLinkUrl(string? rawLink)
    {
        if (string.IsNullOrWhiteSpace(rawLink))
        {
            return null;
        }

        var trimmed = rawLink.Trim();
        if (!trimmed.StartsWith('/') ||
            trimmed.StartsWith("//", StringComparison.Ordinal) ||
            trimmed.Contains('\\'))
        {
            throw new AppException(
                "Đường dẫn điều hướng phải là đường dẫn nội bộ hợp lệ bắt đầu bằng một ký tự '/'.",
                400,
                "VALIDATION_ERROR");
        }

        return trimmed;
    }
}
