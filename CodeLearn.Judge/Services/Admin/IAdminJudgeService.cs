using CodeLearn.Judge.DTOs.Admin;
using CodeLearn.Judge.DTOs.Client;
using CodeLearn.Shared.Models;

namespace CodeLearn.Judge.Services.Admin;

public interface IAdminJudgeService
{
    // Bài tập lập trình
    Task<IReadOnlyList<AdminProblemDto>> GetProblemsAsync(
        string? search = null,
        Guid? categoryId = null,
        string? difficulty = null,
        string? scope = null,
        CancellationToken ct = default);
    Task<AdminProblemDto> CreateProblemAsync(Guid adminUserId, UpsertProblemRequest req, CancellationToken ct = default);
    Task<AdminProblemDto> UpdateProblemAsync(Guid problemId, UpsertProblemRequest req, CancellationToken ct = default);
    Task<AdminProblemDto> CloneProblemAsync(Guid adminUserId, Guid sourceProblemId, CloneProblemRequest req, CancellationToken ct = default);
    Task<AdminProblemDto> UpdateProblemPublishAsync(Guid problemId, bool isPublished, CancellationToken ct = default);
    Task DeleteProblemAsync(Guid problemId, CancellationToken ct = default);

    // Ngôn ngữ lập trình
    Task<IReadOnlyList<ProgrammingLanguageDto>> GetLanguagesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Judge0CatalogLanguageDto>> GetJudge0LanguageCatalogAsync(CancellationToken ct = default);
    Task<ProgrammingLanguageDto> CreateLanguageAsync(UpsertLanguageRequest req, CancellationToken ct = default);
    Task<ProgrammingLanguageDto> UpdateLanguageAsync(Guid languageId, UpsertLanguageRequest req, CancellationToken ct = default);
    Task<ProgrammingLanguageDto> UpdateLanguageActiveAsync(Guid languageId, bool isActive, CancellationToken ct = default);

    // Bộ kiểm thử (Test Cases)
    Task<IReadOnlyList<AdminTestCaseDto>> GetTestCasesAsync(Guid? problemId = null, CancellationToken ct = default);
    Task<AdminTestCaseDto> CreateTestCaseAsync(UpsertTestCaseRequest req, CancellationToken ct = default);
    Task<AdminTestCaseDto> UpdateTestCaseAsync(Guid testCaseId, UpsertTestCaseRequest req, CancellationToken ct = default);
    Task DeleteTestCaseAsync(Guid testCaseId, CancellationToken ct = default);

    // Bài nộp
    Task<PaginatedResult<AdminSubmissionListItemDto>> GetSubmissionsAsync(
        AdminSubmissionFilterQuery query,
        CancellationToken ct = default);
    Task<AdminSubmissionDetailDto> GetSubmissionDetailAsync(Guid submissionId, CancellationToken ct = default);
}
