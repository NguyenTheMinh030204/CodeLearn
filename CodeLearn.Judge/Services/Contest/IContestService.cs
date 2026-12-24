using CodeLearn.Judge.DTOs.Contest;

namespace CodeLearn.Judge.Services.Contest;

public interface IContestService
{
    Task<IReadOnlyList<ContestSummaryDto>> GetPublishedContestsAsync(Guid? currentUserId, CancellationToken ct = default);
    Task<ContestSummaryDto> GetContestDetailAsync(Guid contestId, Guid? currentUserId, CancellationToken ct = default);
    Task RegisterAsync(Guid userId, Guid contestId, CancellationToken ct = default);
    Task<ContestStandingsDto> GetStandingsAsync(Guid contestId, Guid? currentUserId, CancellationToken ct = default);
    Task<ContestProctoringStatusDto> GetProctoringStatusAsync(Guid contestId, Guid userId, CancellationToken ct = default);
    Task<ContestProctoringStatusDto> ReportViolationAsync(Guid contestId, Guid userId, ReportContestViolationRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<ContestSummaryDto>> GetAdminContestsAsync(CancellationToken ct = default);
    Task<ContestSummaryDto> CreateContestAsync(Guid adminUserId, UpsertContestRequest request, CancellationToken ct = default);
    Task<ContestSummaryDto> UpdateContestAsync(Guid contestId, UpsertContestRequest request, CancellationToken ct = default);
    Task DeleteContestAsync(Guid contestId, CancellationToken ct = default);
    Task<IReadOnlyList<AdminContestParticipantDto>> GetAdminParticipantsAsync(Guid contestId, string? search = null, CancellationToken ct = default);
    Task RemoveAdminParticipantAsync(Guid contestId, Guid userId, CancellationToken ct = default);
    Task<AdminContestProctoringDto> GetAdminProctoringAsync(Guid contestId, CancellationToken ct = default);
    Task<IReadOnlyList<AdminContestViolationLogDto>> GetAdminParticipantViolationsAsync(Guid contestId, Guid userId, CancellationToken ct = default);
    Task UnlockParticipantAsync(Guid contestId, Guid userId, Guid adminUserId, bool resetViolationCount, CancellationToken ct = default);
    Task LockParticipantAsync(Guid contestId, Guid userId, string? reason, CancellationToken ct = default);
}
