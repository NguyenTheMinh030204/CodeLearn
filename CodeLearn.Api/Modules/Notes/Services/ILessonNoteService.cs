using CodeLearn.Api.Modules.Notes.DTOs;

namespace CodeLearn.Api.Modules.Notes.Services;

public interface ILessonNoteService
{
    Task<IReadOnlyList<LessonNoteDto>> GetLessonNotesAsync(
        Guid userId,
        Guid lessonId,
        CancellationToken ct = default);

    Task<PagedLessonNotesResponse> GetMyNotesAsync(
        Guid userId,
        Guid? courseId,
        Guid? lessonId,
        string? search,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default);

    Task<LessonNoteDto> CreateAsync(
        Guid userId,
        CreateLessonNoteRequest request,
        CancellationToken ct = default);

    Task<LessonNoteDto> UpdateAsync(
        Guid userId,
        Guid noteId,
        UpdateLessonNoteRequest request,
        CancellationToken ct = default);

    Task DeleteAsync(
        Guid userId,
        Guid noteId,
        CancellationToken ct = default);
}
