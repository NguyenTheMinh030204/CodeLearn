using CodeLearn.Api.Data;
using CodeLearn.Api.Modules.Bookmarks.DTOs;
using CodeLearn.Api.Modules.Bookmarks.Entities;
using CodeLearn.Shared.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CodeLearn.Api.Modules.Bookmarks.Services;

public sealed class BookmarkService(CodeLearnDbContext db) : IBookmarkService
{
    public async Task<IReadOnlyList<BookmarkItemDto>> GetMyBookmarksAsync(
        Guid userId,
        string? targetType,
        CancellationToken ct = default)
    {
        var query = db.UserBookmarks
            .AsNoTracking()
            .Where(b => b.UserId == userId);

        if (!string.IsNullOrWhiteSpace(targetType))
        {
            var normalized = NormalizeTargetType(targetType);
            query = query.Where(b => b.TargetType == normalized);
        }

        var bookmarks = await query
            .OrderByDescending(b => b.CreatedAt)
            .ToListAsync(ct);

        if (bookmarks.Count == 0)
        {
            return [];
        }

        var courseIds = bookmarks.Where(b => b.TargetType == "Course").Select(b => b.TargetId).Distinct().ToList();
        var lessonIds = bookmarks.Where(b => b.TargetType == "Lesson").Select(b => b.TargetId).Distinct().ToList();
        var problemIds = bookmarks.Where(b => b.TargetType == "Problem").Select(b => b.TargetId).Distinct().ToList();

        var courses = courseIds.Count == 0
            ? new Dictionary<Guid, (string Code, string Title, string Level)>()
            : await db.Courses
                .AsNoTracking()
                .Where(c => courseIds.Contains(c.Id) && c.IsPublished)
                .ToDictionaryAsync(c => c.Id, c => (c.Code, c.Title, c.Level), ct);

        var lessons = lessonIds.Count == 0
            ? new Dictionary<Guid, (string Title, string CourseTitle)>()
            : await db.Lessons
                .AsNoTracking()
                .Where(l => lessonIds.Contains(l.Id) && l.IsPublished)
                .Select(l => new { l.Id, l.Title, CourseTitle = l.Chapter.Course.Title })
                .ToDictionaryAsync(l => l.Id, l => (l.Title, l.CourseTitle), ct);

        var problems = problemIds.Count == 0
            ? new Dictionary<Guid, (string Code, string Title, string Difficulty)>()
            : await db.Problems
                .AsNoTracking()
                .Where(p => problemIds.Contains(p.Id) && p.IsPublished)
                .ToDictionaryAsync(p => p.Id, p => (p.Code, p.Title, p.Difficulty), ct);

        var result = new List<BookmarkItemDto>(bookmarks.Count);
        foreach (var b in bookmarks)
        {
            if (b.TargetType == "Course" && courses.TryGetValue(b.TargetId, out var c))
            {
                result.Add(new BookmarkItemDto(
                    b.Id, "Course", b.TargetId, c.Title, null, c.Code,
                    $"/app/courses/{b.TargetId}", c.Level, b.CreatedAt));
            }
            else if (b.TargetType == "Lesson" && lessons.TryGetValue(b.TargetId, out var l))
            {
                result.Add(new BookmarkItemDto(
                    b.Id, "Lesson", b.TargetId, l.Title, l.CourseTitle, null,
                    $"/app/lessons/{b.TargetId}", null, b.CreatedAt));
            }
            else if (b.TargetType == "Problem" && problems.TryGetValue(b.TargetId, out var p))
            {
                result.Add(new BookmarkItemDto(
                    b.Id, "Problem", b.TargetId, p.Title, null, p.Code,
                    $"/app/problems/{b.TargetId}", p.Difficulty, b.CreatedAt));
            }
        }

        return result;
    }

    public async Task<ToggleBookmarkResponse> CheckAsync(
        Guid userId,
        string targetType,
        Guid targetId,
        CancellationToken ct = default)
    {
        var normalized = NormalizeTargetType(targetType);
        var exists = await db.UserBookmarks
            .AsNoTracking()
            .AnyAsync(b => b.UserId == userId && b.TargetType == normalized && b.TargetId == targetId, ct);

        return new ToggleBookmarkResponse(exists);
    }

    public async Task<ToggleBookmarkResponse> ToggleAsync(
        Guid userId,
        ToggleBookmarkRequest request,
        CancellationToken ct = default)
    {
        var normalized = NormalizeTargetType(request.TargetType);

        var existing = await db.UserBookmarks.FirstOrDefaultAsync(
            b => b.UserId == userId && b.TargetType == normalized && b.TargetId == request.TargetId,
            ct);

        if (existing is not null)
        {
            db.UserBookmarks.Remove(existing);
            await db.SaveChangesAsync(ct);
            return new ToggleBookmarkResponse(false);
        }

        var targetExists = normalized switch
        {
            "Course" => await db.Courses.AsNoTracking().AnyAsync(c => c.Id == request.TargetId && c.IsPublished, ct),
            "Lesson" => await db.Lessons.AsNoTracking().AnyAsync(l => l.Id == request.TargetId && l.IsPublished, ct),
            "Problem" => await db.Problems.AsNoTracking().AnyAsync(p => p.Id == request.TargetId && p.IsPublished, ct),
            _ => false
        };

        if (!targetExists)
        {
            throw new NotFoundException("Không tìm thấy nội dung cần lưu.", "BOOKMARK_TARGET_NOT_FOUND");
        }

        db.UserBookmarks.Add(new UserBookmark
        {
            UserId = userId,
            TargetType = normalized,
            TargetId = request.TargetId,
            CreatedAt = DateTimeOffset.UtcNow
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Request song song đã lưu thành công trước đó.
        }

        return new ToggleBookmarkResponse(true);
    }

    private static string NormalizeTargetType(string rawType)
    {
        return rawType.Trim().ToLowerInvariant() switch
        {
            "course" => "Course",
            "lesson" => "Lesson",
            "problem" => "Problem",
            _ => throw new AppException("Loại mục lưu phải là Course, Lesson hoặc Problem.", 400, "VALIDATION_ERROR")
        };
    }
}
