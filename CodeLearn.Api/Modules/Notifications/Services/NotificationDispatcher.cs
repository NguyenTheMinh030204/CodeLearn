using CodeLearn.Api.Data;
using CodeLearn.Api.Modules.Notifications.DTOs;
using CodeLearn.Api.Modules.Notifications.Entities;
using CodeLearn.Api.Modules.Notifications.Hubs;
using CodeLearn.Shared.Notifications;
using Microsoft.AspNetCore.SignalR;

namespace CodeLearn.Api.Modules.Notifications.Services;

public sealed class NotificationDispatcher(
    IServiceScopeFactory scopeFactory,
    IHubContext<NotificationHub> hubContext,
    ILogger<NotificationDispatcher> logger) : INotificationDispatcher
{
    private const int MaxTitleLength = 200;
    private const int MaxSummaryLength = 1000;
    private const int MaxLinkLength = 500;

    public Task DispatchAsync(NotificationMessage message, CancellationToken ct = default)
        => DispatchManyAsync([message], ct);

    public async Task DispatchManyAsync(IEnumerable<NotificationMessage> messages, CancellationToken ct = default)
    {
        var list = messages
            .Where(m => m.UserId != Guid.Empty && !string.IsNullOrWhiteSpace(m.Title))
            .ToList();

        if (list.Count == 0)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var entities = list.Select(m => new Notification
        {
            Id = Guid.NewGuid(),
            UserId = m.UserId,
            Category = NotificationCategories.Normalize(m.Category),
            Title = Truncate(m.Title.Trim(), MaxTitleLength),
            Summary = Truncate((m.Summary ?? string.Empty).Trim(), MaxSummaryLength),
            LinkUrl = string.IsNullOrWhiteSpace(m.LinkUrl) ? null : Truncate(m.LinkUrl.Trim(), MaxLinkLength),
            IsRead = false,
            ReadAt = null,
            CreatedAt = now
        }).ToList();

        try
        {
            // Ghi thông báo bằng DbContext scope riêng để lỗi thông báo không làm rollback giao dịch chính.
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CodeLearnDbContext>();
            await db.Notifications.AddRangeAsync(entities, ct);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không thể lưu {Count} thông báo vào cơ sở dữ liệu.", entities.Count);
            return;
        }

        // Đẩy SignalR theo lô song song để không làm chậm request khi broadcast hàng loạt.
        const int dispatchBatchSize = 50;
        foreach (var batch in entities.Chunk(dispatchBatchSize))
        {
            await Task.WhenAll(batch.Select(SendRealtimeSafeAsync));
        }

        async Task SendRealtimeSafeAsync(Notification entity)
        {
            try
            {
                var dto = new NotificationDto(
                    entity.Id,
                    entity.Category,
                    entity.Title,
                    entity.Summary,
                    entity.LinkUrl,
                    entity.IsRead,
                    entity.ReadAt,
                    entity.CreatedAt);

                await hubContext.Clients
                    .Group(NotificationHub.GetUserGroupName(entity.UserId))
                    .SendAsync("NotificationReceived", dto, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Không thể đẩy SignalR thông báo {NotificationId} cho user {UserId}.", entity.Id, entity.UserId);
            }
        }
    }

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength];
}
