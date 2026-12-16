using CodeLearn.Analytics.DTOs.Admin;

namespace CodeLearn.Analytics.Services.Admin;

public interface IAdminAnalyticsService
{
    Task<AdminDashboardDto> GetDashboardAsync(CancellationToken ct = default);

    Task<IReadOnlyList<AdminBadgeDto>> GetBadgesAsync(CancellationToken ct = default);
    Task<AdminBadgeDto> CreateBadgeAsync(UpsertBadgeRequest req, CancellationToken ct = default);
    Task<AdminBadgeDto> UpdateBadgeAsync(Guid badgeId, UpsertBadgeRequest req, CancellationToken ct = default);
    Task<AdminBadgeDto> UploadBadgeIconAsync(
        Guid badgeId,
        Stream fileStream,
        string fileName,
        string contentType,
        long fileSizeBytes,
        CancellationToken ct = default);
    Task DeleteBadgeAsync(Guid badgeId, CancellationToken ct = default);
}
