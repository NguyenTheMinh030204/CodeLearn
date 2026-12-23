namespace CodeLearn.Api.Modules.Notes.DTOs;

public sealed record CreateLessonNoteRequest(
    Guid LessonId,
    int? TimestampSeconds,
    string Content);

public sealed record UpdateLessonNoteRequest(
    string Content,
    int? TimestampSeconds = null);

public sealed record LessonNoteDto(
    Guid Id,
    Guid LessonId,
    int? TimestampSeconds,
    string Content,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record LessonNoteSummaryItemDto(
    Guid Id,
    Guid LessonId,
    string LessonTitle,
    string ChapterTitle,
    Guid CourseId,
    string CourseTitle,
    int? TimestampSeconds,
    string Content,
    string Url,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    bool IsLocked,
    string? LockReason);

public sealed record PagedLessonNotesResponse(
    IReadOnlyList<LessonNoteSummaryItemDto> Items,
    int TotalCount,
    int Page,
    int PageSize);
