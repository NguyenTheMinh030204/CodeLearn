using CodeLearn.Api.Data;
using CodeLearn.Api.Modules.Bookmarks.DTOs;
using CodeLearn.Api.Modules.Bookmarks.Entities;
using CodeLearn.Judge.Data;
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
            .Where(b => b.UserId == userId && (b.TargetType == "Lesson" || b.TargetType == "Problem"));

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

        var lessonIds = bookmarks.Where(b => b.TargetType == "Lesson").Select(b => b.TargetId).Distinct().ToList();
        var problemIds = bookmarks.Where(b => b.TargetType == "Problem").Select(b => b.TargetId).Distinct().ToList();

        var lessons = lessonIds.Count == 0
            ? new Dictionary<Guid, (string Title, string CourseTitle)>()
            : await db.Lessons
                .AsNoTracking()
                .Where(l =>
                    lessonIds.Contains(l.Id) &&
                    l.IsPublished &&
                    l.Chapter.Course.IsPublished &&
                    l.Chapter.Course.DeletedAt == null)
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
            if (b.TargetType == "Lesson" && lessons.TryGetValue(b.TargetId, out var l))
            {
                var access = await db.EvaluateLessonAccessAsync(userId, b.TargetId, ct);
                if (access.IsHiddenOrNotFound)
                {
                    continue;
                }

                var isLocked = !access.CanAccess;
                var url = isLocked && !string.IsNullOrWhiteSpace(access.RedirectUrl)
                    ? access.RedirectUrl
                    : $"/app/lessons/{b.TargetId}";

                result.Add(new BookmarkItemDto(
                    b.Id,
                    "Lesson",
                    b.TargetId,
                    l.Title,
                    l.CourseTitle,
                    null,
                    url,
                    null,
                    b.CreatedAt,
                    isLocked,
                    isLocked ? access.LockReason : null));
            }
            else if (b.TargetType == "Problem" && problems.TryGetValue(b.TargetId, out var p))
            {
                var access = await db.EvaluateProblemAccessAsync(userId, b.TargetId, ct);
                if (access.IsHiddenOrNotFound)
                {
                    continue;
                }

                var isLocked = !access.CanAccess;
                var url = isLocked && !string.IsNullOrWhiteSpace(access.RedirectUrl)
                    ? access.RedirectUrl
                    : $"/app/problems/{b.TargetId}";

                result.Add(new BookmarkItemDto(
                    b.Id,
                    "Problem",
                    b.TargetId,
                    p.Title,
                    null,
                    p.Code,
                    url,
                    p.Difficulty,
                    b.CreatedAt,
                    isLocked,
                    isLocked ? access.LockReason : null));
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

        var access = normalized switch
        {
            "Lesson" => await db.EvaluateLessonAccessAsync(userId, request.TargetId, ct),
            "Problem" => await db.EvaluateProblemAccessAsync(userId, request.TargetId, ct),
            _ => new ProblemAccessStatus(false, true, "VALIDATION_ERROR", null, null)
        };

        if (!access.CanAccess)
        {
            if (access.IsHiddenOrNotFound)
            {
                throw new NotFoundException("Không tìm thấy nội dung cần lưu.", "BOOKMARK_TARGET_NOT_FOUND");
            }

            throw new ForbiddenException(
                access.LockReason ?? "Bạn chưa đủ quyền để lưu nội dung này.",
                access.ErrorCode ?? "FORBIDDEN");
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
            "lesson" => "Lesson",
            "problem" => "Problem",
            _ => throw new AppException("Loại mục lưu phải là Lesson hoặc Problem.", 400, "VALIDATION_ERROR")
        };
    }
}
