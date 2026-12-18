using CodeLearn.Analytics.DTOs.Admin;
using CodeLearn.Analytics.DTOs.Client;
using CodeLearn.Analytics.Entities;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Analytics.Data;

public interface IAnalyticsDbContext
{
    DbSet<Badge> Badges { get; }
    DbSet<UserBadge> UserBadges { get; }

    Task<ClientDashboardDto> GetClientDashboardAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<LeaderboardEntryDto>> GetLeaderboardRawAsync(
        DateTimeOffset? sinceUtc,
        CancellationToken ct = default);
    Task<PublicLearnerProfileDto?> GetPublicLearnerProfileAsync(Guid userId, CancellationToken ct = default);
    Task<ActivityHeatmapDto?> GetActivityHeatmapAsync(
        Guid userId,
        int days,
        bool requirePublicClient,
        CancellationToken ct = default);
    Task<LearnerProgressSnapshot> GetLearnerProgressSnapshotAsync(Guid userId, CancellationToken ct = default);
    Task<AdminDashboardDto> GetAdminDashboardAsync(CancellationToken ct = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed record LearnerProgressSnapshot(
    int TotalPoints,
    int SolvedCount,
    int CompletedLessonsCount,
    int CompletedCoursesCount);
