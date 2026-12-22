namespace CodeLearn.Judge.DTOs.Client;

public sealed record ProgrammingLanguageDto(
    Guid Id,
    string Code,
    string Name,
    int Judge0LanguageId,
    string MonacoLanguage,
    string DefaultTemplate,
    bool IsActive);

public sealed record ProblemFilterQuery(
    string? Search = null,
    Guid? CategoryId = null,
    string? Difficulty = null,
    string? Status = null,
    int Page = 1,
    int PageSize = 20);

public sealed record ProblemListItemDto(
    Guid Id,
    Guid CategoryId,
    Guid? LessonId,
    string Code,
    string Title,
    string Slug,
    string DescriptionMarkdown,
    string Difficulty,
    int TimeLimitMs,
    int MemoryLimitKb,
    string ProblemType,
    string? SqlInitScript,
    int? AttemptDurationMinutes,
    bool IsPublished,
    Guid? CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string CategoryName,
    bool IsSolved,
    int AttemptCount,
    int AllowedLanguageCount,
    bool HasStartedAttempt = false,
    string Scope = "Practice");

public sealed record ProblemDto(
    Guid Id,
    Guid CategoryId,
    Guid? LessonId,
    string Code,
    string Title,
    string Slug,
    string DescriptionMarkdown,
    string Difficulty,
    int TimeLimitMs,
    int MemoryLimitKb,
    string ProblemType,
    string? SqlInitScript,
    int? AttemptDurationMinutes,
    bool IsPublished,
    Guid? CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string Scope = "Practice");

public sealed record AllowedLanguageDto(
    Guid Id,
    string Code,
    string Name,
    int Judge0LanguageId,
    string MonacoLanguage,
    string DefaultTemplate,
    bool IsActive,
    string StarterCode);

public sealed record PublicTestCaseDto(
    Guid Id,
    Guid ProblemId,
    string Input,
    string ExpectedOutput,
    bool IsSample,
    string? Explanation,
    int OrderIndex);

public sealed record ProblemAttemptDto(
    Guid ProblemId,
    DateTimeOffset StartedAt,
    DateTimeOffset DeadlineAt,
    bool IsOvertime);

public sealed record ProblemDetailDto(
    ProblemDto Problem,
    string CategoryName,
    IReadOnlyList<AllowedLanguageDto> AllowedLanguages,
    IReadOnlyList<PublicTestCaseDto> SampleTestCases,
    bool IsSolved,
    DateTimeOffset? AttemptStartedAt = null,
    DateTimeOffset? AttemptDeadlineAt = null,
    bool IsOvertime = false);

public sealed record RunCodeRequest(
    Guid ProblemId,
    Guid LanguageId,
    string SourceCode,
    string? CustomInput = null);

public sealed record RunSampleResultDto(
    Guid TestCaseId,
    int OrderIndex,
    bool Passed,
    string Input,
    string ExpectedOutput,
    string ActualOutput);

public sealed record RunCodeResultDto(
    string Status,
    string Stdout,
    string? Stderr,
    int ExecutionTimeMs,
    int MemoryUsedKb,
    IReadOnlyList<RunSampleResultDto> SampleResults);

public sealed record SubmitCodeRequest(
    Guid ProblemId,
    Guid LanguageId,
    string SourceCode,
    Guid? ContestId = null);

public sealed record SubmitCodeResponseDto(
    Guid SubmissionId,
    string Code,
    string Status,
    DateTimeOffset SubmittedAt);

public sealed record SubmissionFilterQuery(
    Guid? ProblemId = null,
    Guid? LanguageId = null,
    string? Status = null,
    int Page = 1,
    int PageSize = 20);

public sealed record SubmissionListItemDto(
    Guid Id,
    string Code,
    Guid UserId,
    Guid ProblemId,
    string ProblemCode,
    string ProblemTitle,
    Guid LanguageId,
    string LanguageName,
    string SourceCode,
    string Status,
    int? ExecutionTimeMs,
    int? MemoryUsedKb,
    string? CompileOutput,
    string? ErrorMessage,
    bool IsOvertime,
    DateTimeOffset SubmittedAt,
    DateTimeOffset? JudgedAt);

public sealed record SubmissionSampleTestResultDto(
    Guid Id,
    Guid SubmissionId,
    Guid TestCaseId,
    bool IsSample,
    int OrderIndex,
    string Status,
    int? ExecutionTimeMs,
    int? MemoryUsedKb,
    string Input,
    string ExpectedOutput,
    string? ActualOutput,
    string? Stderr);

public sealed record HiddenTestSummaryDto(
    int TotalHidden,
    int PassedHidden);

public sealed record SubmissionDetailDto(
    Guid Id,
    string Code,
    Guid UserId,
    Guid ProblemId,
    string ProblemCode,
    string ProblemTitle,
    Guid LanguageId,
    string LanguageName,
    string SourceCode,
    string Status,
    int? ExecutionTimeMs,
    int? MemoryUsedKb,
    string? CompileOutput,
    string? ErrorMessage,
    bool IsOvertime,
    DateTimeOffset SubmittedAt,
    DateTimeOffset? JudgedAt,
    IReadOnlyList<SubmissionSampleTestResultDto> SampleTestResults,
    HiddenTestSummaryDto HiddenTestSummary);
