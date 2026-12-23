namespace CodeLearn.Learning.DTOs.Admin;

public sealed record AdminQuizOptionDto(
    Guid Id,
    string Content,
    bool IsCorrect,
    int OrderIndex);

public sealed record AdminQuizQuestionDto(
    Guid Id,
    Guid LessonId,
    Guid? RelatedLessonId,
    string? RelatedLessonTitle,
    string ContentMarkdown,
    string? Explanation,
    int OrderIndex,
    bool IsActive,
    IReadOnlyList<AdminQuizOptionDto> Options,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record UpsertQuizOptionRequest(
    string Content,
    bool IsCorrect,
    int OrderIndex);

public sealed record UpsertQuizQuestionRequest(
    string ContentMarkdown,
    string? Explanation,
    Guid? RelatedLessonId,
    int OrderIndex,
    bool IsActive,
    IReadOnlyList<UpsertQuizOptionRequest> Options);
