namespace CodeLearn.Learning.DTOs.Admin;

public sealed record AdminCategoryDto(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    int DisplayOrder,
    int CourseCount);

public sealed record CreateCategoryRequest(
    string Code,
    string Name,
    string? Description,
    int DisplayOrder);

public sealed record UpdateCategoryRequest(
    string Name,
    string? Description,
    int DisplayOrder);

public sealed record AdminCourseFilterQuery(
    string? Search = null,
    Guid? CategoryId = null,
    bool IncludeDeleted = false);

public sealed record AdminCourseDto(
    Guid Id,
    Guid CategoryId,
    string CategoryName,
    string Code,
    string Title,
    string Slug,
    string? Description,
    string? ThumbnailUrl,
    string Level,
    bool IsPublished,
    int ChapterCount,
    int LessonCount,
    int EnrolledCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? DeletedAt);

public sealed record UpsertCourseRequest(
    Guid CategoryId,
    string Code,
    string Title,
    string Slug,
    string? Description,
    string? ThumbnailUrl,
    string Level,
    bool IsPublished);

public sealed record AdminChapterDto(
    Guid Id,
    Guid CourseId,
    string CourseTitle,
    string Title,
    string? Description,
    int OrderIndex,
    int LessonCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record UpsertChapterRequest(
    Guid CourseId,
    string Title,
    string? Description,
    int OrderIndex);

public sealed record AdminLessonDto(
    Guid Id,
    Guid ChapterId,
    string ChapterTitle,
    Guid CourseId,
    string CourseTitle,
    string Title,
    string Slug,
    string ContentMarkdown,
    string? VideoUrl,
    int? DurationMinutes,
    int OrderIndex,
    bool IsPublished,
    string EmbeddingStatus,
    DateTimeOffset? LastEmbeddedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string LessonType = "Theory",
    Guid? ProblemId = null,
    int PassScorePercent = 80,
    int? QuizQuestionCount = null);

public sealed record UpsertLessonRequest(
    Guid ChapterId,
    string Title,
    string Slug,
    string ContentMarkdown,
    string? VideoUrl,
    int? DurationMinutes,
    int OrderIndex,
    bool IsPublished,
    string LessonType = "Theory",
    Guid? ProblemId = null,
    Guid? InsertAfterLessonId = null,
    int PassScorePercent = 80,
    int? QuizQuestionCount = null);

public sealed record LessonEmbedResponse(
    Guid LessonId,
    string EmbeddingStatus,
    int ChunkCount,
    DateTimeOffset LastEmbeddedAt);

public sealed record UpsertResourceRequest(
    Guid LessonId,
    string Title,
    string ResourceType,
    string Url,
    long? FileSizeBytes);

public sealed record AdminLearningResourceDto(
    Guid Id,
    Guid LessonId,
    string LessonTitle,
    string Title,
    string ResourceType,
    string Url,
    long? FileSizeBytes,
    DateTimeOffset CreatedAt);

public sealed record UpdatePublishStatusRequest(bool IsPublished);

public sealed record UploadThumbnailResponse(string ThumbnailUrl);

public sealed record EnrolledLearnerSummary(
    Guid UserId,
    string FullName,
    string Email,
    string? AvatarUrl);

public sealed record AdminCourseEnrollmentFilterQuery(
    string? Search = null,
    string? Status = null);

public sealed record AdminCourseEnrollmentDto(
    Guid UserId,
    string FullName,
    string Email,
    string? AvatarUrl,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? CompletedAt,
    int CompletedLessonsCount,
    int TotalLessonsCount,
    int ProgressPercent);

public sealed record AdminCourseReviewFilterQuery(
    Guid? CourseId = null,
    int? Rating = null,
    string? ReplyStatus = null,
    string? Search = null);

public sealed record AdminCourseReviewDto(
    Guid Id,
    Guid CourseId,
    string CourseTitle,
    Guid UserId,
    string UserFullName,
    string UserEmail,
    string? UserAvatarUrl,
    int Rating,
    string? Comment,
    string? AdminReply,
    DateTimeOffset? AdminRepliedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record AdminReplyReviewRequest(string? Reply);

public sealed record AdminFaqItemDto(
    Guid Id,
    string Question,
    string Answer,
    string Category,
    int DisplayOrder,
    bool IsPublished,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record UpsertFaqRequest(
    string Question,
    string Answer,
    string Category,
    int DisplayOrder,
    bool IsPublished);
