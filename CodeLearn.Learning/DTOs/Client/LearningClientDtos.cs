namespace CodeLearn.Learning.DTOs.Client;

public sealed record CategoryDto(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    int DisplayOrder);

public sealed record CourseFilterQuery(
    string? Search = null,
    Guid? CategoryId = null,
    string? Level = null,
    bool EnrolledOnly = false,
    int Page = 1,
    int PageSize = 12);

public sealed record CourseListItemDto(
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
    DateTimeOffset UpdatedAt,
    int TotalDurationMinutes = 0,
    int EnrolledCount = 0,
    double? AverageRating = null,
    int RatingCount = 0);

public sealed record LessonOutlineDto(
    Guid Id,
    string Title,
    string Slug,
    int? DurationMinutes,
    int OrderIndex,
    bool IsCompleted,
    bool IsLocked = false,
    string LessonType = "Theory",
    Guid? ProblemId = null,
    int PassScorePercent = 80,
    int? QuizQuestionCount = null);

public sealed record ChapterOutlineDto(
    Guid Id,
    Guid CourseId,
    string Title,
    string? Description,
    int OrderIndex,
    IReadOnlyList<LessonOutlineDto> Lessons);

public sealed record CourseDetailDto(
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
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ChapterOutlineDto> Chapters,
    int TotalDurationMinutes = 0,
    int EnrolledCount = 0,
    double? AverageRating = null,
    int RatingCount = 0);

public sealed record CourseReviewDto(
    Guid Id,
    Guid CourseId,
    Guid UserId,
    string UserFullName,
    string? UserAvatarUrl,
    int Rating,
    string? Comment,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? AdminReply = null,
    DateTimeOffset? AdminRepliedAt = null);

public sealed record CourseReviewsResponseDto(
    double? AverageRating,
    int RatingCount,
    CourseReviewDto? MyReview,
    IReadOnlyList<CourseReviewDto> Reviews);

public sealed record UpsertCourseReviewRequest(
    int Rating,
    string? Comment);

public sealed record FaqItemDto(
    Guid Id,
    string Question,
    string Answer,
    string Category,
    int DisplayOrder);

public sealed record EnrollmentDto(
    Guid UserId,
    Guid CourseId,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? CompletedAt);

public sealed record LessonContentDto(
    Guid Id,
    Guid ChapterId,
    string Title,
    string Slug,
    string ContentMarkdown,
    string? VideoUrl,
    int? DurationMinutes,
    int OrderIndex,
    bool IsPublished,
    string EmbeddingStatus,
    DateTimeOffset? LastEmbeddedAt,
    string LessonType = "Theory",
    Guid? ProblemId = null,
    int PassScorePercent = 80,
    int? QuizQuestionCount = null);

public sealed record LessonChapterSummaryDto(
    Guid Id,
    string Title,
    int OrderIndex);

public sealed record LessonCourseSummaryDto(
    Guid Id,
    Guid CategoryId,
    string Title,
    string Slug);

public sealed record LearningResourceDto(
    Guid Id,
    Guid LessonId,
    string Title,
    string ResourceType,
    string Url,
    long? FileSizeBytes,
    DateTimeOffset CreatedAt);

public sealed record RelatedProblemDto(
    Guid Id,
    string Code,
    string Title,
    string Difficulty);

public sealed record LessonDetailDto(
    LessonContentDto Lesson,
    LessonChapterSummaryDto Chapter,
    LessonCourseSummaryDto Course,
    bool IsEnrolled,
    bool IsCompleted,
    IReadOnlyList<LearningResourceDto> Resources,
    IReadOnlyList<RelatedProblemDto> RelatedProblems,
    Guid? PrevLessonId,
    Guid? NextLessonId,
    IReadOnlyList<ChapterOutlineDto> Chapters,
    int MinStudySeconds = 0,
    int RemainingStudySeconds = 0);

public sealed record LessonHeartbeatRequest(bool IsResume = false);

public sealed record LessonHeartbeatDto(
    int MinStudySeconds,
    int AccumulatedSeconds,
    int RemainingStudySeconds);

public sealed record UpdateLessonProgressRequest(bool IsCompleted);

public sealed record LessonProgressDto(
    Guid UserId,
    Guid LessonId,
    bool IsCompleted,
    DateTimeOffset? CompletedAt,
    DateTimeOffset LastAccessedAt,
    int CourseProgressPercent);

public sealed record CourseProgressDto(
    Guid CourseId,
    int TotalLessons,
    int CompletedLessons,
    int ProgressPercent,
    DateTimeOffset? CompletedAt);

public sealed record FeaturedVideoDto(
    Guid LessonId,
    Guid CourseId,
    string Title,
    string CourseTitle,
    string VideoUrl,
    string? ThumbnailUrl,
    string DurationText,
    long? ViewCount,
    long? LikeCount,
    long? CommentCount);
