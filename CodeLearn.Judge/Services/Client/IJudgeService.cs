using CodeLearn.Judge.DTOs.Client;
using CodeLearn.Shared.Models;

namespace CodeLearn.Judge.Services.Client;

public interface IJudgeService
{
    Task<IReadOnlyList<ProgrammingLanguageDto>> GetActiveLanguagesAsync(CancellationToken ct = default);

    Task<PaginatedResult<ProblemListItemDto>> GetProblemsAsync(
        ProblemFilterQuery query,
        Guid? currentUserId,
        CancellationToken ct = default);

    Task<ProblemDetailDto> GetProblemDetailAsync(
        string idOrSlug,
        Guid? currentUserId,
        CancellationToken ct = default);

    Task<ProblemAttemptDto> StartProblemAttemptAsync(
        Guid userId,
        Guid problemId,
        CancellationToken ct = default);

    Task<RunCodeResultDto> RunCodeAsync(
        Guid userId,
        RunCodeRequest request,
        CancellationToken ct = default);

    Task<SubmitCodeResponseDto> SubmitCodeAsync(
        Guid userId,
        SubmitCodeRequest request,
        string? idempotencyKey = null,
        CancellationToken ct = default);

    Task<PaginatedResult<SubmissionListItemDto>> GetSubmissionsAsync(
        Guid userId,
        SubmissionFilterQuery query,
        CancellationToken ct = default);

    Task<SubmissionDetailDto> GetSubmissionDetailAsync(
        Guid submissionId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default);
}
