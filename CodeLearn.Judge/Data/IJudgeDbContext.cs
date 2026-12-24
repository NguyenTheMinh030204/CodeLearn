using CodeLearn.Judge.DTOs.Admin;
using CodeLearn.Judge.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CodeLearn.Judge.Data;

public interface IJudgeDbContext
{
    DbSet<ProgrammingLanguage> ProgrammingLanguages { get; }
    DbSet<CategoryLanguage> CategoryLanguages { get; }
    DbSet<Problem> Problems { get; }
    DbSet<ProblemLanguage> ProblemLanguages { get; }
    DbSet<TestCase> TestCases { get; }
    DbSet<Submission> Submissions { get; }
    DbSet<SubmissionTestResult> SubmissionTestResults { get; }
    DbSet<UserSolvedProblem> UserSolvedProblems { get; }
    DbSet<ProblemAttempt> ProblemAttempts { get; }
    DbSet<Contest> Contests { get; }
    DbSet<ContestProblem> ContestProblems { get; }
    DbSet<ContestParticipant> ContestParticipants { get; }
    DbSet<ContestViolationLog> ContestViolationLogs { get; }
    DatabaseFacade Database { get; }

    Task<bool> CategoryExistsAsync(Guid categoryId, CancellationToken ct = default);
    Task<string?> GetCategoryNameAsync(Guid categoryId, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, string>> GetCategoryNamesAsync(IReadOnlyCollection<Guid> categoryIds, CancellationToken ct = default);
    Task<bool> LessonExistsAsync(Guid lessonId, CancellationToken ct = default);
    Task<bool> IsProblemAttachedToLessonAsync(Guid problemId, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, JudgeUserSummary>> GetUserSummariesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct = default);
    Task<IReadOnlyList<UnlockedBadgeDto>> EvaluateAndUnlockBadgesAsync(Guid userId, CancellationToken ct = default);
    Task MarkPracticeLessonsCompletedAsync(Guid userId, Guid problemId, DateTimeOffset completedAt, CancellationToken ct = default);
    Task<ProblemAccessStatus> EvaluateProblemAccessAsync(Guid? userId, Guid problemId, CancellationToken ct = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed record ProblemAccessStatus(
    bool CanAccess,
    bool IsHiddenOrNotFound,
    string? ErrorCode,
    string? LockReason,
    string? RedirectUrl);
