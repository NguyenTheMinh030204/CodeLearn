using CodeLearn.Api.Data;
using CodeLearn.Api.Modules.Notes.DTOs;
using CodeLearn.Api.Modules.Notes.Entities;
using CodeLearn.Judge.Data;
using CodeLearn.Shared.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Api.Modules.Notes.Services;

public sealed class LessonNoteService(CodeLearnDbContext db) : ILessonNoteService
{
    private const int MaxContentLength = 2000;

    public async Task<IReadOnlyList<LessonNoteDto>> GetLessonNotesAsync(
        Guid userId,
        Guid lessonId,
        CancellationToken ct = default)
    {
        var access = await db.EvaluateLessonAccessAsync(userId, lessonId, ct);
        if (access.IsHiddenOrNotFound)
        {
            throw new NotFoundException("Không tìm thấy bài học.", "LESSON_NOT_FOUND");
        }

        if (!access.CanAccess)
        {
            throw new ForbiddenException(
                access.LockReason ?? "Bạn chưa có quyền truy cập bài học này.",
                "LESSON_LOCKED");
        }

        return await db.LessonNotes
            .AsNoTracking()
            .Where(n => n.UserId == userId && n.LessonId == lessonId)
            .OrderBy(n => n.TimestampSeconds == null ? 1 : 0)
            .ThenBy(n => n.TimestampSeconds)
            .ThenBy(n => n.CreatedAt)
            .Select(n => new LessonNoteDto(
                n.Id,
                n.LessonId,
                n.TimestampSeconds,
                n.Content,
                n.CreatedAt,
                n.UpdatedAt))
            .ToListAsync(ct);
    }

    public async Task<PagedLessonNotesResponse> GetMyNotesAsync(
        Guid userId,
        Guid? courseId,
        Guid? lessonId,
        string? search,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 100);

        var query =
            from n in db.LessonNotes.AsNoTracking()
            join l in db.Lessons.AsNoTracking() on n.LessonId equals l.Id
            join ch in db.Chapters.AsNoTracking() on l.ChapterId equals ch.Id
            join c in db.Courses.AsNoTracking() on ch.CourseId equals c.Id
            where n.UserId == userId
                && l.IsPublished
                && c.IsPublished
                && c.DeletedAt == null
            select new
            {
                n.Id,
                n.LessonId,
                LessonTitle = l.Title,
                ChapterTitle = ch.Title,
                CourseId = c.Id,
                CourseTitle = c.Title,
                n.TimestampSeconds,
                n.Content,
                n.CreatedAt,
                n.UpdatedAt
            };

        if (courseId.HasValue)
        {
            query = query.Where(x => x.CourseId == courseId.Value);
        }

        if (lessonId.HasValue)
        {
            query = query.Where(x => x.LessonId == lessonId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(x =>
                x.Content.ToLower().Contains(term) ||
                x.LessonTitle.ToLower().Contains(term) ||
                x.CourseTitle.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(ct);
        if (totalCount == 0)
        {
            return new PagedLessonNotesResponse([], 0, safePage, safePageSize);
        }

        var rows = await query
            .OrderByDescending(x => x.UpdatedAt)
            .ThenByDescending(x => x.CreatedAt)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(ct);

        // Kiểm tra quyền truy cập một lần cho mỗi bài học xuất hiện trong trang hiện tại.
        var accessByLesson = new Dictionary<Guid, ProblemAccessStatus>();
        foreach (var distinctLessonId in rows.Select(r => r.LessonId).Distinct())
        {
            accessByLesson[distinctLessonId] = await db.EvaluateLessonAccessAsync(userId, distinctLessonId, ct);
        }

        var items = new List<LessonNoteSummaryItemDto>(rows.Count);
        foreach (var row in rows)
        {
            var access = accessByLesson[row.LessonId];
            if (access.IsHiddenOrNotFound)
            {
                continue;
            }

            var isLocked = !access.CanAccess;
            var baseUrl = isLocked && !string.IsNullOrWhiteSpace(access.RedirectUrl)
                ? access.RedirectUrl
                : $"/app/lessons/{row.LessonId}";
            var url = row.TimestampSeconds is int ts && !isLocked
                ? $"{baseUrl}?t={ts}"
                : baseUrl;

            items.Add(new LessonNoteSummaryItemDto(
                row.Id,
                row.LessonId,
                row.LessonTitle,
                row.ChapterTitle,
                row.CourseId,
                row.CourseTitle,
                row.TimestampSeconds,
                row.Content,
                url,
                row.CreatedAt,
                row.UpdatedAt,
                isLocked,
                isLocked ? access.LockReason : null));
        }

        return new PagedLessonNotesResponse(items, totalCount, safePage, safePageSize);
    }

    public async Task<LessonNoteDto> CreateAsync(
        Guid userId,
        CreateLessonNoteRequest request,
        CancellationToken ct = default)
    {
        var content = ValidateContent(request.Content);
        ValidateTimestamp(request.TimestampSeconds);

        var access = await db.EvaluateLessonAccessAsync(userId, request.LessonId, ct);
        if (access.IsHiddenOrNotFound)
        {
            throw new NotFoundException("Không tìm thấy bài học.", "LESSON_NOT_FOUND");
        }

        if (!access.CanAccess)
        {
            throw new ForbiddenException(
                access.LockReason ?? "Bạn chưa có quyền ghi chú trên bài học này.",
                "LESSON_LOCKED");
        }

        var note = new LessonNote
        {
            UserId = userId,
            LessonId = request.LessonId,
            TimestampSeconds = request.TimestampSeconds,
            Content = content
        };

        db.LessonNotes.Add(note);
        await db.SaveChangesAsync(ct);

        return MapToDto(note);
    }

    public async Task<LessonNoteDto> UpdateAsync(
        Guid userId,
        Guid noteId,
        UpdateLessonNoteRequest request,
        CancellationToken ct = default)
    {
        var content = ValidateContent(request.Content);
        ValidateTimestamp(request.TimestampSeconds);

        var note = await db.LessonNotes.FirstOrDefaultAsync(n => n.Id == noteId, ct)
            ?? throw new NotFoundException("Không tìm thấy ghi chú.", "NOTE_NOT_FOUND");

        if (note.UserId != userId)
        {
            throw new ForbiddenException("Bạn không có quyền chỉnh sửa ghi chú này.", "FORBIDDEN");
        }

        note.Content = content;
        if (request.TimestampSeconds.HasValue)
        {
            note.TimestampSeconds = request.TimestampSeconds;
        }

        await db.SaveChangesAsync(ct);
        return MapToDto(note);
    }

    public async Task DeleteAsync(
        Guid userId,
        Guid noteId,
        CancellationToken ct = default)
    {
        var note = await db.LessonNotes.FirstOrDefaultAsync(n => n.Id == noteId, ct)
            ?? throw new NotFoundException("Không tìm thấy ghi chú.", "NOTE_NOT_FOUND");

        if (note.UserId != userId)
        {
            throw new ForbiddenException("Bạn không có quyền xóa ghi chú này.", "FORBIDDEN");
        }

        db.LessonNotes.Remove(note);
        await db.SaveChangesAsync(ct);
    }

    private static string ValidateContent(string? rawContent)
    {
        var trimmed = rawContent?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new AppException("Nội dung ghi chú không được để trống.", 400, "INVALID_NOTE_CONTENT");
        }

        if (trimmed.Length > MaxContentLength)
        {
            throw new AppException(
                $"Nội dung ghi chú không được vượt quá {MaxContentLength} ký tự.",
                400,
                "NOTE_CONTENT_TOO_LONG");
        }

        return trimmed;
    }

    private static void ValidateTimestamp(int? timestampSeconds)
    {
        if (timestampSeconds.HasValue && timestampSeconds.Value < 0)
        {
            throw new AppException("Mốc thời gian video không hợp lệ.", 400, "INVALID_TIMESTAMP");
        }
    }

    private static LessonNoteDto MapToDto(LessonNote note) =>
        new(
            note.Id,
            note.LessonId,
            note.TimestampSeconds,
            note.Content,
            note.CreatedAt,
            note.UpdatedAt);
}
