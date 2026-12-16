namespace CodeLearn.Analytics.DTOs.Admin;

public sealed record SubmissionByDayDto(
    string DateLabel,
    int Submissions,
    int Accepted);

public sealed record RecentSubmissionSummaryDto(
    Guid Id,
    string UserName,
    string ProblemTitle,
    string Status,
    DateTimeOffset SubmittedAt);

public sealed record AdminDashboardDto(
    int TotalUsers,
    int TotalCourses,
    int TotalLessons,
    int TotalProblems,
    int TotalSubmissions,
    int TotalAiCalls,
    IReadOnlyList<SubmissionByDayDto> SubmissionsByDay,
    IReadOnlyList<RecentSubmissionSummaryDto> RecentSubmissions);

public sealed record AdminBadgeDto(
    Guid Id,
    string Code,
    string Name,
    string Description,
    string? IconUrl,
    string CriteriaType,
    int CriteriaThreshold,
    int EarnedCount);

public sealed record UpsertBadgeRequest(
    string Code,
    string Name,
    string Description,
    string? IconUrl,
    string CriteriaType,
    int CriteriaThreshold);
