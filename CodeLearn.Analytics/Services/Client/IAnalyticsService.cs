using CodeLearn.Analytics.DTOs.Client;

namespace CodeLearn.Analytics.Services.Client;

public interface IAnalyticsService
{
    Task<ClientDashboardDto> GetClientDashboardAsync(Guid userId, CancellationToken ct = default);

    Task<IReadOnlyList<LeaderboardEntryDto>> GetLeaderboardAsync(
        Guid? currentUserId,
        string? period,
        CancellationToken ct = default);

    Task<PublicLearnerProfileDto> GetPublicLearnerProfileAsync(Guid userId, CancellationToken ct = default);

    Task<ActivityHeatmapDto> GetMyActivityHeatmapAsync(Guid userId, int days, CancellationToken ct = default);

    Task<ActivityHeatmapDto> GetPublicActivityHeatmapAsync(Guid userId, int days, CancellationToken ct = default);

    Task<AchievementsResponseDto> GetAchievementsAsync(Guid userId, CancellationToken ct = default);
}
