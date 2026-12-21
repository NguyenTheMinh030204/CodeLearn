using System.Text.Json;
using CodeLearn.Analytics.Data;
using CodeLearn.Analytics.DTOs.Client;
using CodeLearn.Analytics.Entities;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Analytics.Services.Client;

public sealed class AnalyticsService(
    IAnalyticsDbContext db,
    IRedisCacheService cache) : IAnalyticsService
{
    private static readonly TimeZoneInfo VietnamTz = TimeZoneInfo.CreateCustomTimeZone(
        "Vietnam",
        TimeSpan.FromHours(7),
        "Vietnam Standard Time",
        "Vietnam Standard Time");

    public Task<ClientDashboardDto> GetClientDashboardAsync(Guid userId, CancellationToken ct = default)
        => db.GetClientDashboardAsync(userId, ct);

    public async Task<IReadOnlyList<LeaderboardEntryDto>> GetLeaderboardAsync(
        Guid? currentUserId,
        string? period,
        CancellationToken ct = default)
    {
        var normalized = (period ?? "all").Trim().ToLowerInvariant();
        if (normalized is not ("week" or "month" or "all"))
        {
            normalized = "all";
        }

        var cacheKey = $"analytics:leaderboard:{normalized}";
        var cachedJson = await cache.GetAsync(cacheKey);
        IReadOnlyList<LeaderboardEntryDto> rows;

        if (!string.IsNullOrEmpty(cachedJson))
        {
            rows = JsonSerializer.Deserialize<List<LeaderboardEntryDto>>(cachedJson) ?? [];
        }
        else
        {
            var nowVn = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, VietnamTz);
            DateTimeOffset? sinceUtc = normalized switch
            {
                "week" => new DateTimeOffset(nowVn.Date.AddDays(-6), TimeSpan.FromHours(7)).ToUniversalTime(),
                "month" => new DateTimeOffset(nowVn.Date.AddDays(-29), TimeSpan.FromHours(7)).ToUniversalTime(),
                _ => null
            };

            rows = await db.GetLeaderboardRawAsync(sinceUtc, ct);
            await cache.SetAsync(cacheKey, JsonSerializer.Serialize(rows), TimeSpan.FromSeconds(60));
        }

        if (!currentUserId.HasValue)
        {
            return rows;
        }

        return rows
            .Select(r => r with { IsCurrentUser = r.UserId == currentUserId.Value })
            .ToList();
    }

    public async Task<PublicLearnerProfileDto> GetPublicLearnerProfileAsync(Guid userId, CancellationToken ct = default)
    {
        return await db.GetPublicLearnerProfileAsync(userId, ct)
            ?? throw new NotFoundException("Không tìm thấy hồ sơ học viên.", "LEARNER_NOT_FOUND");
    }

    public async Task<ActivityHeatmapDto> GetMyActivityHeatmapAsync(
        Guid userId,
        int days,
        CancellationToken ct = default)
    {
        var clampedDays = Math.Clamp(days <= 0 ? 365 : days, 30, 365);
        return await db.GetActivityHeatmapAsync(userId, clampedDays, requirePublicClient: false, ct)
            ?? new ActivityHeatmapDto(0, 0, false, 0, 0, []);
    }

    public async Task<ActivityHeatmapDto> GetPublicActivityHeatmapAsync(
        Guid userId,
        int days,
        CancellationToken ct = default)
    {
        var clampedDays = Math.Clamp(days <= 0 ? 365 : days, 30, 365);
        return await db.GetActivityHeatmapAsync(userId, clampedDays, requirePublicClient: true, ct)
            ?? throw new NotFoundException("Không tìm thấy hồ sơ học viên.", "LEARNER_NOT_FOUND");
    }

    public async Task<AchievementsResponseDto> GetAchievementsAsync(Guid userId, CancellationToken ct = default)
    {
        var snapshot = await db.GetLearnerProgressSnapshotAsync(userId, ct);

        List<Badge>? badges = null;
        var cachedBadgesJson = await cache.GetAsync(RedisCacheKeys.BadgesCatalog);
        if (!string.IsNullOrEmpty(cachedBadgesJson))
        {
            badges = JsonSerializer.Deserialize<List<Badge>>(cachedBadgesJson);
        }

        if (badges is null)
        {
            badges = await db.Badges
                .AsNoTracking()
                .OrderBy(b => b.CriteriaType)
                .ThenBy(b => b.CriteriaThreshold)
                .ToListAsync(ct);
            await cache.SetAsync(RedisCacheKeys.BadgesCatalog, JsonSerializer.Serialize(badges), TimeSpan.FromHours(2));
        }

        var earnedMap = await db.UserBadges
            .AsNoTracking()
            .Where(ub => ub.UserId == userId)
            .ToDictionaryAsync(ub => ub.BadgeId, ub => ub.EarnedAt, ct);

        var items = badges.Select(b =>
        {
            var currentProgress = b.CriteriaType switch
            {
                "SolvedCount" => snapshot.SolvedCount,
                "TotalPoints" => snapshot.TotalPoints,
                "LessonsCompleted" => snapshot.CompletedLessonsCount,
                "CoursesCompleted" => snapshot.CompletedCoursesCount,
                _ => 0
            };

            var isEarned = earnedMap.TryGetValue(b.Id, out var earnedAt);
            return new AchievementBadgeDto(
                b.Id,
                b.Code,
                b.Name,
                b.Description,
                b.IconUrl,
                b.CriteriaType,
                b.CriteriaThreshold,
                isEarned,
                isEarned ? earnedAt : null,
                Math.Min(currentProgress, b.CriteriaThreshold));
        }).ToList();

        return new AchievementsResponseDto(
            snapshot.TotalPoints,
            snapshot.SolvedCount,
            snapshot.CompletedLessonsCount,
            snapshot.CompletedCoursesCount,
            items);
    }
}
