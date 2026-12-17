namespace CodeLearn.Learning.DTOs;

public sealed record RoadmapCourseItemDto(
    Guid CourseId,
    string CourseCode,
    string CourseTitle,
    string CourseSlug,
    string? ThumbnailUrl,
    string Level,
    string CategoryName,
    string CategoryCode,
    int LessonCount,
    int TotalDurationMinutes,
    bool IsPublished,
    int OrderIndex,
    bool IsEnrolled,
    int CompletedLessonsCount,
    int ProgressPercent);

public sealed record RoadmapDto(
    Guid Id,
    string Code,
    string Title,
    string? Description,
    bool IsPublished,
    int CourseCount,
    int TotalLessons,
    int TotalDurationMinutes,
    int CompletedCoursesCount,
    int ProgressPercent,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<RoadmapCourseItemDto> Courses);

public sealed record UpsertRoadmapRequest(
    string Title,
    string? Description,
    bool IsPublished,
    IReadOnlyList<Guid> CourseIds);
