using CodeLearn.Analytics.Data;
using CodeLearn.Analytics.DTOs.Admin;
using CodeLearn.Analytics.Entities;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Storage;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Analytics.Services.Admin;

public sealed class AdminAnalyticsService(
    IAnalyticsDbContext db,
    IStorageService storage) : IAdminAnalyticsService
{
    private static readonly HashSet<string> AllowedCriteriaTypes = new(StringComparer.Ordinal)
    {
        "SolvedCount",
        "TotalPoints",
        "LessonsCompleted",
        "CoursesCompleted"
    };

    private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg",
        ".jpeg",
        ".png",
        ".webp"
    };

    public Task<AdminDashboardDto> GetDashboardAsync(CancellationToken ct = default)
        => db.GetAdminDashboardAsync(ct);

    public async Task<IReadOnlyList<AdminBadgeDto>> GetBadgesAsync(CancellationToken ct = default)
    {
        var badges = await db.Badges
            .AsNoTracking()
            .OrderBy(b => b.CriteriaType)
            .ThenBy(b => b.CriteriaThreshold)
            .ToListAsync(ct);

        var counts = await db.UserBadges
            .AsNoTracking()
            .GroupBy(ub => ub.BadgeId)
            .Select(g => new { BadgeId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.BadgeId, x => x.Count, ct);

        return badges.Select(b => new AdminBadgeDto(
            b.Id,
            b.Code,
            b.Name,
            b.Description,
            b.IconUrl,
            b.CriteriaType,
            b.CriteriaThreshold,
            counts.GetValueOrDefault(b.Id, 0))).ToList();
    }

    public async Task<AdminBadgeDto> CreateBadgeAsync(UpsertBadgeRequest req, CancellationToken ct = default)
    {
        var (code, name, description, criteriaType) = ValidateBadgeRequest(req);

        if (await db.Badges.AnyAsync(b => b.Code == code, ct))
        {
            throw new ConflictException($"Mã huy hiệu \"{code}\" đã tồn tại.", "BADGE_CODE_EXISTS");
        }

        var badge = new Badge
        {
            Code = code,
            Name = name,
            Description = description,
            IconUrl = string.IsNullOrWhiteSpace(req.IconUrl) ? null : req.IconUrl.Trim(),
            CriteriaType = criteriaType,
            CriteriaThreshold = req.CriteriaThreshold
        };

        db.Badges.Add(badge);
        await db.SaveChangesAsync(ct);

        return new AdminBadgeDto(
            badge.Id,
            badge.Code,
            badge.Name,
            badge.Description,
            badge.IconUrl,
            badge.CriteriaType,
            badge.CriteriaThreshold,
            0);
    }

    public async Task<AdminBadgeDto> UpdateBadgeAsync(
        Guid badgeId,
        UpsertBadgeRequest req,
        CancellationToken ct = default)
    {
        var badge = await db.Badges.FirstOrDefaultAsync(b => b.Id == badgeId, ct)
            ?? throw new NotFoundException("Không tìm thấy huy hiệu.", "BADGE_NOT_FOUND");

        var (code, name, description, criteriaType) = ValidateBadgeRequest(req);

        if (code != badge.Code && await db.Badges.AnyAsync(b => b.Code == code && b.Id != badgeId, ct))
        {
            throw new ConflictException($"Mã huy hiệu \"{code}\" đã tồn tại.", "BADGE_CODE_EXISTS");
        }

        badge.Code = code;
        badge.Name = name;
        badge.Description = description;
        badge.IconUrl = string.IsNullOrWhiteSpace(req.IconUrl) ? null : req.IconUrl.Trim();
        badge.CriteriaType = criteriaType;
        badge.CriteriaThreshold = req.CriteriaThreshold;

        await db.SaveChangesAsync(ct);

        var earnedCount = await db.UserBadges.AsNoTracking().CountAsync(ub => ub.BadgeId == badgeId, ct);

        return new AdminBadgeDto(
            badge.Id,
            badge.Code,
            badge.Name,
            badge.Description,
            badge.IconUrl,
            badge.CriteriaType,
            badge.CriteriaThreshold,
            earnedCount);
    }

    public async Task<AdminBadgeDto> UploadBadgeIconAsync(
        Guid badgeId,
        Stream fileStream,
        string fileName,
        string contentType,
        long fileSizeBytes,
        CancellationToken ct = default)
    {
        var badge = await db.Badges.FirstOrDefaultAsync(b => b.Id == badgeId, ct)
            ?? throw new NotFoundException("Không tìm thấy huy hiệu.", "BADGE_NOT_FOUND");

        if (fileSizeBytes <= 0 || fileSizeBytes > 2 * 1024 * 1024)
        {
            throw new AppException("Kích thước ảnh icon tối đa 2MB.", 400, "VALIDATION_ERROR");
        }

        var ext = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(ext) || !AllowedImageExtensions.Contains(ext))
        {
            throw new AppException("Chỉ hỗ trợ ảnh định dạng .jpg, .jpeg, .png, .webp.", 400, "VALIDATION_ERROR");
        }

        var objectKey = $"badges/{badge.Code.ToLowerInvariant()}-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}{ext.ToLowerInvariant()}";
        var url = await storage.UploadFileAsync(fileStream, objectKey, contentType, fileSizeBytes, ct);

        badge.IconUrl = url;
        await db.SaveChangesAsync(ct);

        var earnedCount = await db.UserBadges.AsNoTracking().CountAsync(ub => ub.BadgeId == badgeId, ct);

        return new AdminBadgeDto(
            badge.Id,
            badge.Code,
            badge.Name,
            badge.Description,
            badge.IconUrl,
            badge.CriteriaType,
            badge.CriteriaThreshold,
            earnedCount);
    }

    public async Task DeleteBadgeAsync(Guid badgeId, CancellationToken ct = default)
    {
        var badge = await db.Badges.FirstOrDefaultAsync(b => b.Id == badgeId, ct)
            ?? throw new NotFoundException("Không tìm thấy huy hiệu.", "BADGE_NOT_FOUND");

        db.Badges.Remove(badge);
        await db.SaveChangesAsync(ct);
    }

    private static (string Code, string Name, string Description, string CriteriaType) ValidateBadgeRequest(UpsertBadgeRequest req)
    {
        var code = (req.Code ?? string.Empty).Trim().ToUpperInvariant().Replace(' ', '_');
        var name = (req.Name ?? string.Empty).Trim();
        var description = (req.Description ?? string.Empty).Trim();
        var criteriaType = (req.CriteriaType ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(code) || code.Length > 50)
        {
            throw new AppException("Mã huy hiệu phải từ 1 đến 50 ký tự.", 400, "VALIDATION_ERROR");
        }
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
        {
            throw new AppException("Tên huy hiệu phải từ 1 đến 100 ký tự.", 400, "VALIDATION_ERROR");
        }
        if (!AllowedCriteriaTypes.Contains(criteriaType))
        {
            throw new AppException(
                "Loại tiêu chí phải thuộc SolvedCount, TotalPoints, LessonsCompleted hoặc CoursesCompleted.",
                400,
                "VALIDATION_ERROR");
        }
        if (req.CriteriaThreshold < 1)
        {
            throw new AppException("Ngưỡng mở khóa huy hiệu phải lớn hơn hoặc bằng 1.", 400, "VALIDATION_ERROR");
        }

        return (code, name, description, criteriaType);
    }
}
