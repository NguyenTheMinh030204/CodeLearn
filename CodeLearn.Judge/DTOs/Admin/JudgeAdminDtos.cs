namespace CodeLearn.Judge.DTOs.Admin;

public sealed record JudgeUserSummary(
    Guid UserId,
    string FullName,
    string Email);

public sealed record UnlockedBadgeDto(
    Guid Id,
    string Code,
    string Name);

public sealed record SubmissionGradedEvent(
    Guid SubmissionId,
    string Code,
    string Status,
    int? ExecutionTimeMs,
    int? MemoryUsedKb,
    int PassedTests,
    int TotalTests,
    int PointsAwarded,
    bool IsOvertime,
    IReadOnlyList<UnlockedBadgeDto> NewlyUnlockedBadges,
    DateTimeOffset JudgedAt);

public sealed record AdminProblemDto(
    Guid Id,
    Guid CategoryId,
    string CategoryName,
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
    IReadOnlyList<Guid> LanguageIds,
    int LanguageCount,
    int TestCaseCount,
    int SubmissionCount,
    string Scope = "Practice");

public sealed record UpsertProblemRequest(
    Guid CategoryId,
    Guid? LessonId,
    string? Code,
    string Title,
    string? Slug,
    string DescriptionMarkdown,
    string Difficulty,
    int TimeLimitMs,
    int MemoryLimitKb,
    string ProblemType,
    string? SqlInitScript,
    int? AttemptDurationMinutes,
    bool IsPublished,
    IReadOnlyList<Guid>? LanguageIds,
    Dictionary<Guid, string?>? StarterCodes = null,
    string? Scope = null);

public sealed record CloneProblemRequest(
    string TargetScope,
    Guid? LessonId = null,
    string? Title = null);

public sealed record UpdateProblemPublishRequest(bool IsPublished);

public sealed record UpsertLanguageRequest(
    string Code,
    string Name,
    int Judge0LanguageId,
    string MonacoLanguage,
    string DefaultTemplate,
    bool IsActive);

public sealed record UpdateLanguageActiveRequest(bool IsActive);

public sealed record Judge0CatalogLanguageDto(
    int Judge0LanguageId,
    string Name,
    string SuggestedCode,
    string SuggestedMonacoLanguage,
    string SuggestedDefaultTemplate);

public sealed record AdminTestCaseDto(
    Guid Id,
    Guid ProblemId,
    string ProblemCode,
    string ProblemTitle,
    string Input,
    string ExpectedOutput,
    bool IsSample,
    string? Explanation,
    int OrderIndex);

public sealed record UpsertTestCaseRequest(
    Guid ProblemId,
    string Input,
    string ExpectedOutput,
    bool IsSample,
    string? Explanation,
    int OrderIndex);

public sealed record AdminSubmissionFilterQuery(
    Guid? UserId = null,
    Guid? ProblemId = null,
    string? Status = null,
    int Page = 1,
    int PageSize = 20);

public sealed record AdminSubmissionListItemDto(
    Guid Id,
    string Code,
    Guid UserId,
    string UserName,
    string UserEmail,
    Guid ProblemId,
    string ProblemCode,
    string ProblemTitle,
    Guid LanguageId,
    string LanguageName,
    string Status,
    int? ExecutionTimeMs,
    int? MemoryUsedKb,
    bool IsOvertime,
    DateTimeOffset SubmittedAt);

public sealed record AdminSubmissionCoreDto(
    Guid Id,
    string Code,
    Guid UserId,
    Guid ProblemId,
    Guid LanguageId,
    string SourceCode,
    string Status,
    int? ExecutionTimeMs,
    int? MemoryUsedKb,
    string? CompileOutput,
    string? ErrorMessage,
    bool IsOvertime,
    DateTimeOffset SubmittedAt,
    DateTimeOffset? JudgedAt);

public sealed record AdminSubmissionTestResultDto(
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

public sealed record AdminSubmissionDetailDto(
    AdminSubmissionCoreDto Submission,
    string UserName,
    string UserEmail,
    string ProblemCode,
    string ProblemTitle,
    string LanguageName,
    IReadOnlyList<AdminSubmissionTestResultDto> TestResults);
