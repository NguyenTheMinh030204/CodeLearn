namespace CodeLearn.Analytics.DTOs.Client;

public sealed record ActivityChartPointDto(
    string DateLabel,
    int LessonsCompleted,
    int SubmissionsCount);

public sealed record DashboardRecentCourseDto(
    Guid Id,
    Guid CategoryId,
    string CategoryName,
    string CategoryCode,
    string Code,
    string Title,
    string Slug,
    string? Description,
    string? ThumbnailUrl,
    string Level,
    bool IsPublished,
    int ChapterCount,
    int LessonCount,
    int CompletedLessonsCount,
    int ProgressPercent,
    bool IsEnrolled,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record DashboardRecommendedProblemDto(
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
    int AllowedLanguageCount);

public sealed record ClientDashboardDto(
    int EnrolledCoursesCount,
    int CompletedLessonsCount,
    int SolvedProblemsCount,
    int TotalSubmissionsCount,
    double AcceptedRatePercent,
    int TotalPoints,
    IReadOnlyList<ActivityChartPointDto> ActivityChart,
    IReadOnlyList<DashboardRecentCourseDto> RecentCourses,
    IReadOnlyList<DashboardRecommendedProblemDto> RecommendedProblems);

public sealed record LeaderboardEntryDto(
    int Rank,
    Guid UserId,
    string FullName,
    string? AvatarUrl,
    int SolvedCount,
    int TotalPoints,
    int AcceptedCount,
    bool IsCurrentUser,
    int? TotalSolveDurationSeconds = null);

public sealed record SolvedByDifficultyDto(
    int Easy,
    int Medium,
    int Hard);

public sealed record EarnedBadgeSummaryDto(
    Guid Id,
    string Code,
    string Name,
    string? IconUrl);

public sealed record ActivityHeatmapDayDto(
    string Date,
    int LessonsCompleted,
    int SubmissionsCount,
    int Total,
    int Level);

public sealed record ActivityHeatmapDto(
    int CurrentStreak,
    int LongestStreak,
    bool IsActiveToday,
    int TotalActiveDays,
    int TotalActivities,
    IReadOnlyList<ActivityHeatmapDayDto> Days);

public sealed record CategorySkillDto(
    string CategoryCode,
    string CategoryName,
    int LessonsCompleted,
    int ProblemsSolved);

public sealed record CompletedCourseSummaryDto(
    Guid CourseId,
    string Code,
    string Title,
    string CategoryName,
    string Level,
    DateTimeOffset CompletedAt);

public sealed record RecentContestSummaryDto(
    Guid ContestId,
    string Code,
    string Title,
    DateTimeOffset StartAt,
    int SolvedCount,
    int TotalProblems,
    int TotalPoints);

public sealed record PublicLearnerProfileDto(
    Guid UserId,
    string FullName,
    string? AvatarUrl,
    string? Bio,
    DateTimeOffset JoinedAt,
    int Rank,
    int TotalPoints,
    int SolvedCount,
    int AcceptedCount,
    int TotalSubmissionsCount,
    int AcceptedRatePercent,
    SolvedByDifficultyDto SolvedByDifficulty,
    int LessonsCompleted,
    int CoursesCompleted,
    int EnrolledCoursesCount,
    int TotalBadgesCount,
    IReadOnlyList<EarnedBadgeSummaryDto> EarnedBadges,
    IReadOnlyList<CategorySkillDto> CategorySkills,
    IReadOnlyList<CompletedCourseSummaryDto> CompletedCourses,
    IReadOnlyList<RecentContestSummaryDto> RecentContests);

public sealed record AchievementBadgeDto(
    Guid Id,
    string Code,
    string Name,
    string Description,
    string? IconUrl,
    string CriteriaType,
    int CriteriaThreshold,
    bool IsEarned,
    DateTimeOffset? EarnedAt,
    int CurrentProgress);

public sealed record AchievementsResponseDto(
    int TotalPoints,
    int SolvedCount,
    int LessonsCompleted,
    int CoursesCompleted,
    IReadOnlyList<AchievementBadgeDto> Badges);
