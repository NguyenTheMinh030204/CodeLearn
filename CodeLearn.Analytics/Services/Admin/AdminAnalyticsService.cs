using System.Text.Json;
using System.Text.RegularExpressions;
using CodeLearn.Analytics.Data;
using CodeLearn.Analytics.DTOs.Admin;
using CodeLearn.Analytics.Entities;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Storage;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CodeLearn.Analytics.Services.Admin;

public sealed class AdminAnalyticsService(
    IAnalyticsDbContext db,
    IStorageService storage,
    IRedisCacheService cache) : IAdminAnalyticsService
{
    private const long MaxBadgeIconSizeBytes = 2 * 1024 * 1024;
    private static readonly TimeSpan AdminDashboardCacheTtl = TimeSpan.FromSeconds(30);
    private static readonly Regex BadgeCodeRegex = new("^[A-Z0-9_-]{1,50}$", RegexOptions.Compiled);

    private static readonly HashSet<string> AllowedCriteriaTypes = new(StringComparer.Ordinal)
    {
        "SolvedCount",
        "TotalPoints",
        "LessonsCompleted",
        "CoursesCompleted"
    };

    public async Task<AdminDashboardDto> GetDashboardAsync(CancellationToken ct = default)
    {
        var cachedJson = await cache.GetAsync(RedisCacheKeys.AdminDashboard);
        if (!string.IsNullOrEmpty(cachedJson))
        {
            var cached = JsonSerializer.Deserialize<AdminDashboardDto>(cachedJson);
            if (cached is not null)
            {
                return cached;
            }
        }

        var dashboard = await db.GetAdminDashboardAsync(ct);
        await cache.SetAsync(RedisCacheKeys.AdminDashboard, JsonSerializer.Serialize(dashboard), AdminDashboardCacheTtl);
        return dashboard;
    }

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
        var (code, name, description, iconUrl, criteriaType) = ValidateBadgeRequest(req);

        if (await db.Badges.AnyAsync(b => b.Code == code, ct))
        {
            throw new ConflictException($"Mã huy hiệu \"{code}\" đã tồn tại.", "BADGE_CODE_EXISTS");
        }

        var badge = new Badge
        {
            Code = code,
            Name = name,
            Description = description,
            IconUrl = iconUrl,
            CriteriaType = criteriaType,
            CriteriaThreshold = req.CriteriaThreshold
        };

        db.Badges.Add(badge);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException($"Mã huy hiệu \"{code}\" đã tồn tại.", "BADGE_CODE_EXISTS");
        }

        await cache.DeleteAsync(RedisCacheKeys.BadgesCatalog);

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

        var (code, name, description, iconUrl, criteriaType) = ValidateBadgeRequest(req);

        if (code != badge.Code && await db.Badges.AnyAsync(b => b.Code == code && b.Id != badgeId, ct))
        {
            throw new ConflictException($"Mã huy hiệu \"{code}\" đã tồn tại.", "BADGE_CODE_EXISTS");
        }

        badge.Code = code;
        badge.Name = name;
        badge.Description = description;
        badge.IconUrl = iconUrl;
        badge.CriteriaType = criteriaType;
        badge.CriteriaThreshold = req.CriteriaThreshold;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException($"Mã huy hiệu \"{code}\" đã tồn tại.", "BADGE_CODE_EXISTS");
        }

        await cache.DeleteAsync(RedisCacheKeys.BadgesCatalog);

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

        var validatedImage = await ImageUploadValidator.ValidateAsync(
            fileStream,
            fileName,
            fileSizeBytes,
            MaxBadgeIconSizeBytes,
            "Kích thước ảnh icon tối đa 2MB.",
            sizeErrorCode: "VALIDATION_ERROR",
            typeErrorCode: "VALIDATION_ERROR",
            ct: ct);

        var safePrefixSegment = BadgeCodeRegex.IsMatch(badge.Code)
            ? badge.Code.ToLowerInvariant()
            : badge.Id.ToString("N");
        var ownedPrefix = $"badges/{safePrefixSegment}-";
        var oldIconUrl = badge.IconUrl;
        var objectKey = $"{ownedPrefix}{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}{validatedImage.Extension}";
        var url = await storage.UploadFileAsync(fileStream, objectKey, validatedImage.CanonicalContentType, fileSizeBytes, ct);

        badge.IconUrl = url;
        await db.SaveChangesAsync(ct);
        await cache.DeleteAsync(RedisCacheKeys.BadgesCatalog);

        if (!string.IsNullOrWhiteSpace(oldIconUrl) && oldIconUrl != url)
        {
            try
            {
                await storage.DeleteFileByUrlAsync(oldIconUrl, ownedPrefix, ct);
            }
            catch
            {
                // Xóa icon cũ nếu được, lỗi thì bỏ qua vì DB đã lưu URL mới.
            }
        }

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
        await cache.DeleteAsync(RedisCacheKeys.BadgesCatalog);
    }

    private static (string Code, string Name, string Description, string? IconUrl, string CriteriaType) ValidateBadgeRequest(UpsertBadgeRequest req)
    {
        var code = (req.Code ?? string.Empty).Trim().ToUpperInvariant().Replace(' ', '_');
        var name = (req.Name ?? string.Empty).Trim();
        var description = (req.Description ?? string.Empty).Trim();
        var criteriaType = (req.CriteriaType ?? string.Empty).Trim();

        if (!BadgeCodeRegex.IsMatch(code))
        {
            throw new AppException("Mã huy hiệu phải từ 1 đến 50 ký tự và chỉ gồm chữ cái A-Z, chữ số, gạch dưới hoặc gạch nối.", 400, "VALIDATION_ERROR");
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

        string? validatedIconUrl = null;
        if (!string.IsNullOrWhiteSpace(req.IconUrl))
        {
            var trimmedIconUrl = req.IconUrl.Trim();
            if (!Uri.TryCreate(trimmedIconUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new AppException("IconUrl phải là URL http hoặc https hợp lệ.", 400, "VALIDATION_ERROR");
            }

            validatedIconUrl = trimmedIconUrl;
        }

        return (code, name, description, validatedIconUrl, criteriaType);
    }
}
