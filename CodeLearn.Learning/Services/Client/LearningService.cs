using CodeLearn.Learning.Data;
using CodeLearn.Learning.DTOs.Client;
using CodeLearn.Learning.Entities;
using CodeLearn.Learning.Services.Admin;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CodeLearn.Learning.Services.Client;

public sealed class LearningService(ILearningDbContext db) : ILearningService
{
    public async Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken ct = default)
    {
        return await db.Categories
            .AsNoTracking()
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Name)
            .Select(c => new CategoryDto(
                c.Id,
                c.Code,
                c.Name,
                c.Description,
                c.ThumbnailUrl,
                c.DisplayOrder))
            .ToListAsync(ct);
    }

    public async Task<PaginatedResult<CourseListItemDto>> GetCoursesAsync(
        CourseFilterQuery query,
        Guid? currentUserId,
        CancellationToken ct = default)
    {
        LearningInputValidator.ValidatePagination(query.Page, query.PageSize, maxPageSize: 100);
        var normalizedLevel = LearningInputValidator.ValidateOptionalCourseLevel(query.Level);

        var coursesQuery = db.Courses
            .AsNoTracking()
            .Where(c => c.DeletedAt == null && c.IsPublished);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{query.Search.Trim()}%";
            coursesQuery = coursesQuery.Where(c =>
                EF.Functions.ILike(c.Title, pattern) ||
                EF.Functions.ILike(c.Code, pattern));
        }

        if (query.CategoryId.HasValue)
        {
            coursesQuery = coursesQuery.Where(c => c.CategoryId == query.CategoryId.Value);
        }

        if (normalizedLevel is not null)
        {
            var levelLower = normalizedLevel.ToLowerInvariant();
            coursesQuery = coursesQuery.Where(c => c.Level.ToLower() == levelLower);
        }

        var total = await coursesQuery.CountAsync(ct);

        var pageRows = await coursesQuery
            .OrderByDescending(c => c.CreatedAt)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(c => new
            {
                c.Id,
                c.CategoryId,
                CategoryName = c.Category.Name,
                CategoryCode = c.Category.Code,
                c.Code,
                c.Title,
                c.Slug,
                c.Description,
                c.ThumbnailUrl,
                c.Level,
                c.IsPublished,
                ChapterCount = c.Chapters.Count,
                LessonCount = c.Chapters.SelectMany(ch => ch.Lessons).Count(l => l.IsPublished),
                c.CreatedAt,
                c.UpdatedAt
            })
            .ToListAsync(ct);

        var enrolledSet = new HashSet<Guid>();
        var completedCountByCourse = new Dictionary<Guid, int>();

        if (currentUserId.HasValue && pageRows.Count > 0)
        {
            var courseIds = pageRows.Select(r => r.Id).ToList();

            var enrolledIds = await db.Enrollments
                .AsNoTracking()
                .Where(e => e.UserId == currentUserId.Value && courseIds.Contains(e.CourseId))
                .Select(e => e.CourseId)
                .ToListAsync(ct);
            enrolledSet = enrolledIds.ToHashSet();

            var completedCounts = await db.LessonProgresses
                .AsNoTracking()
                .Where(lp =>
                    lp.UserId == currentUserId.Value &&
                    lp.IsCompleted &&
                    lp.Lesson.IsPublished &&
                    courseIds.Contains(lp.Lesson.Chapter.CourseId))
                .GroupBy(lp => lp.Lesson.Chapter.CourseId)
                .Select(g => new { CourseId = g.Key, Count = g.Count() })
                .ToListAsync(ct);
            completedCountByCourse = completedCounts.ToDictionary(x => x.CourseId, x => x.Count);
        }

        var items = pageRows.Select(r =>
        {
            var completedCount = completedCountByCourse.GetValueOrDefault(r.Id, 0);
            var progressPercent = CalculateProgressPercent(completedCount, r.LessonCount);

            return new CourseListItemDto(
                r.Id,
                r.CategoryId,
                r.CategoryName,
                r.CategoryCode,
                r.Code,
                r.Title,
                r.Slug,
                r.Description,
                r.ThumbnailUrl,
                r.Level,
                r.IsPublished,
                r.ChapterCount,
                r.LessonCount,
                completedCount,
                progressPercent,
                enrolledSet.Contains(r.Id),
                r.CreatedAt,
                r.UpdatedAt);
        }).ToList();

        return PaginatedResult<CourseListItemDto>.Create(items, total, query.Page, query.PageSize);
    }

    public async Task<CourseDetailDto> GetCourseDetailAsync(
        string idOrSlug,
        Guid? currentUserId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(idOrSlug))
        {
            throw new AppException("Mã hoặc slug khóa học không được để trống.", 400, "VALIDATION_ERROR");
        }

        var trimmed = idOrSlug.Trim();
        var isGuid = Guid.TryParse(trimmed, out var courseGuid);
        var normalizedSlug = trimmed.ToLowerInvariant();

        var course = await db.Courses
            .AsNoTracking()
            .AsSplitQuery()
            .Where(c => c.DeletedAt == null && c.IsPublished)
            .Where(c => isGuid ? c.Id == courseGuid : c.Slug == normalizedSlug)
            .Select(c => new
            {
                c.Id,
                c.CategoryId,
                CategoryName = c.Category.Name,
                CategoryCode = c.Category.Code,
                c.Code,
                c.Title,
                c.Slug,
                c.Description,
                c.ThumbnailUrl,
                c.Level,
                c.IsPublished,
                c.CreatedAt,
                c.UpdatedAt,
                Chapters = c.Chapters
                    .OrderBy(ch => ch.OrderIndex)
                    .Select(ch => new
                    {
                        ch.Id,
                        ch.CourseId,
                        ch.Title,
                        ch.Description,
                        ch.OrderIndex,
                        Lessons = ch.Lessons
                            .Where(l => l.IsPublished)
                            .OrderBy(l => l.OrderIndex)
                            .Select(l => new
                            {
                                l.Id,
                                l.Title,
                                l.Slug,
                                l.DurationMinutes,
                                l.OrderIndex
                            })
                            .ToList()
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy khóa học.", "COURSE_NOT_FOUND");

        var isEnrolled = false;
        var completedLessonIds = new HashSet<Guid>();

        if (currentUserId.HasValue)
        {
            isEnrolled = await db.Enrollments
                .AsNoTracking()
                .AnyAsync(e => e.UserId == currentUserId.Value && e.CourseId == course.Id, ct);

            var completedIds = await db.LessonProgresses
                .AsNoTracking()
                .Where(lp =>
                    lp.UserId == currentUserId.Value &&
                    lp.IsCompleted &&
                    lp.Lesson.IsPublished &&
                    lp.Lesson.Chapter.CourseId == course.Id)
                .Select(lp => lp.LessonId)
                .ToListAsync(ct);
            completedLessonIds = completedIds.ToHashSet();
        }

        var chapters = course.Chapters
            .Select(ch => new ChapterOutlineDto(
                ch.Id,
                ch.CourseId,
                ch.Title,
                ch.Description,
                ch.OrderIndex,
                ch.Lessons.Select(l => new LessonOutlineDto(
                    l.Id,
                    l.Title,
                    l.Slug,
                    l.DurationMinutes,
                    l.OrderIndex,
                    completedLessonIds.Contains(l.Id))).ToList()))
            .ToList();

        var totalLessons = chapters.Sum(ch => ch.Lessons.Count);
        var completedCount = chapters.Sum(ch => ch.Lessons.Count(l => l.IsCompleted));
        var progressPercent = CalculateProgressPercent(completedCount, totalLessons);

        return new CourseDetailDto(
            course.Id,
            course.CategoryId,
            course.CategoryName,
            course.CategoryCode,
            course.Code,
            course.Title,
            course.Slug,
            course.Description,
            course.ThumbnailUrl,
            course.Level,
            course.IsPublished,
            chapters.Count,
            totalLessons,
            completedCount,
            progressPercent,
            isEnrolled,
            course.CreatedAt,
            course.UpdatedAt,
            chapters);
    }

    public async Task<EnrollmentDto> EnrollCourseAsync(Guid userId, Guid courseId, CancellationToken ct = default)
    {
        var courseExists = await db.Courses
            .AsNoTracking()
            .AnyAsync(c => c.Id == courseId && c.DeletedAt == null && c.IsPublished, ct);

        if (!courseExists)
        {
            throw new NotFoundException("Không tìm thấy khóa học.", "COURSE_NOT_FOUND");
        }

        var alreadyEnrolled = await db.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.UserId == userId && e.CourseId == courseId, ct);

        if (alreadyEnrolled)
        {
            throw new ConflictException("Bạn đã đăng ký khóa học này rồi.", "ALREADY_ENROLLED");
        }

        var enrollment = new Enrollment
        {
            UserId = userId,
            CourseId = courseId,
            EnrolledAt = DateTimeOffset.UtcNow,
            CompletedAt = null
        };

        db.Enrollments.Add(enrollment);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Handles concurrent enrollment requests hitting the composite PK (user_id, course_id).
            throw new ConflictException("Bạn đã đăng ký khóa học này rồi.", "ALREADY_ENROLLED");
        }

        return new EnrollmentDto(
            enrollment.UserId,
            enrollment.CourseId,
            enrollment.EnrolledAt,
            enrollment.CompletedAt);
    }

    public async Task<LessonDetailDto> GetLessonDetailAsync(
        Guid userId,
        bool isAdmin,
        Guid lessonId,
        CancellationToken ct = default)
    {
        var lessonInfo = await db.Lessons
            .AsNoTracking()
            .Where(l => l.Id == lessonId && l.Chapter.Course.DeletedAt == null)
            .Select(l => new
            {
                l.Id,
                l.ChapterId,
                l.Title,
                l.Slug,
                l.ContentMarkdown,
                l.VideoUrl,
                l.DurationMinutes,
                l.OrderIndex,
                l.IsPublished,
                l.EmbeddingStatus,
                l.LastEmbeddedAt,
                Chapter = new LessonChapterSummaryDto(l.Chapter.Id, l.Chapter.Title, l.Chapter.OrderIndex),
                CourseId = l.Chapter.CourseId,
                CourseTitle = l.Chapter.Course.Title,
                CourseSlug = l.Chapter.Course.Slug,
                CourseIsPublished = l.Chapter.Course.IsPublished,
                Resources = l.LearningResources
                    .OrderBy(r => r.CreatedAt)
                    .Select(r => new LearningResourceDto(
                        r.Id,
                        r.LessonId,
                        r.Title,
                        r.ResourceType,
                        r.Url,
                        r.FileSizeBytes,
                        r.CreatedAt))
                    .ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (lessonInfo is null || (!isAdmin && (!lessonInfo.IsPublished || !lessonInfo.CourseIsPublished)))
        {
            throw new NotFoundException("Không tìm thấy bài học.", "LESSON_NOT_FOUND");
        }

        var isEnrolled = await db.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.UserId == userId && e.CourseId == lessonInfo.CourseId, ct);

        if (!isEnrolled && !isAdmin)
        {
            throw new ForbiddenException(
                "Bạn cần đăng ký khóa học trước khi xem nội dung bài học này.",
                "FORBIDDEN_LESSON_ACCESS");
        }

        var courseChaptersRaw = await db.Chapters
            .AsNoTracking()
            .Where(ch => ch.CourseId == lessonInfo.CourseId)
            .OrderBy(ch => ch.OrderIndex)
            .Select(ch => new
            {
                ch.Id,
                ch.CourseId,
                ch.Title,
                ch.Description,
                ch.OrderIndex,
                Lessons = ch.Lessons
                    .Where(l => isAdmin || l.IsPublished)
                    .OrderBy(l => l.OrderIndex)
                    .Select(l => new
                    {
                        l.Id,
                        l.Title,
                        l.Slug,
                        l.DurationMinutes,
                        l.OrderIndex
                    })
                    .ToList()
            })
            .ToListAsync(ct);

        var completedLessonIds = (await db.LessonProgresses
            .AsNoTracking()
            .Where(lp =>
                lp.UserId == userId &&
                lp.IsCompleted &&
                lp.Lesson.Chapter.CourseId == lessonInfo.CourseId)
            .Select(lp => lp.LessonId)
            .ToListAsync(ct))
            .ToHashSet();

        var chapters = courseChaptersRaw
            .Select(ch => new ChapterOutlineDto(
                ch.Id,
                ch.CourseId,
                ch.Title,
                ch.Description,
                ch.OrderIndex,
                ch.Lessons.Select(l => new LessonOutlineDto(
                    l.Id,
                    l.Title,
                    l.Slug,
                    l.DurationMinutes,
                    l.OrderIndex,
                    completedLessonIds.Contains(l.Id))).ToList()))
            .ToList();

        var orderedLessonIds = chapters
            .SelectMany(ch => ch.Lessons)
            .Select(l => l.Id)
            .ToList();

        var currentIndex = orderedLessonIds.IndexOf(lessonId);
        Guid? prevLessonId = currentIndex > 0 ? orderedLessonIds[currentIndex - 1] : null;
        Guid? nextLessonId = currentIndex >= 0 && currentIndex < orderedLessonIds.Count - 1
            ? orderedLessonIds[currentIndex + 1]
            : null;

        var relatedProblems = await db.GetPublishedRelatedProblemsAsync(lessonId, ct);

        return new LessonDetailDto(
            new LessonContentDto(
                lessonInfo.Id,
                lessonInfo.ChapterId,
                lessonInfo.Title,
                lessonInfo.Slug,
                lessonInfo.ContentMarkdown,
                lessonInfo.VideoUrl,
                lessonInfo.DurationMinutes,
                lessonInfo.OrderIndex,
                lessonInfo.IsPublished,
                lessonInfo.EmbeddingStatus,
                lessonInfo.LastEmbeddedAt),
            lessonInfo.Chapter,
            new LessonCourseSummaryDto(lessonInfo.CourseId, lessonInfo.CourseTitle, lessonInfo.CourseSlug),
            isEnrolled,
            completedLessonIds.Contains(lessonId),
            lessonInfo.Resources,
            relatedProblems,
            prevLessonId,
            nextLessonId,
            chapters);
    }

    public async Task<LessonProgressDto> UpdateLessonProgressAsync(
        Guid userId,
        bool isAdmin,
        Guid lessonId,
        UpdateLessonProgressRequest request,
        CancellationToken ct = default)
    {
        var lessonInfo = await db.Lessons
            .AsNoTracking()
            .Where(l => l.Id == lessonId && l.Chapter.Course.DeletedAt == null)
            .Select(l => new
            {
                l.Id,
                l.IsPublished,
                CourseId = l.Chapter.CourseId,
                CourseIsPublished = l.Chapter.Course.IsPublished
            })
            .FirstOrDefaultAsync(ct);

        if (lessonInfo is null || (!isAdmin && (!lessonInfo.IsPublished || !lessonInfo.CourseIsPublished)))
        {
            throw new NotFoundException("Không tìm thấy bài học.", "LESSON_NOT_FOUND");
        }

        var enrollment = await db.Enrollments
            .FirstOrDefaultAsync(e => e.UserId == userId && e.CourseId == lessonInfo.CourseId, ct);

        if (enrollment is null && !isAdmin)
        {
            throw new ForbiddenException(
                "Bạn cần đăng ký khóa học trước khi cập nhật tiến độ bài học.",
                "FORBIDDEN_LESSON_ACCESS");
        }

        var now = DateTimeOffset.UtcNow;
        var progress = await db.LessonProgresses
            .FirstOrDefaultAsync(lp => lp.UserId == userId && lp.LessonId == lessonId, ct);

        if (progress is null)
        {
            progress = new LessonProgress
            {
                UserId = userId,
                LessonId = lessonId,
                IsCompleted = request.IsCompleted,
                CompletedAt = request.IsCompleted ? now : null,
                LastAccessedAt = now
            };
            db.LessonProgresses.Add(progress);
        }
        else
        {
            progress.LastAccessedAt = now;
            if (request.IsCompleted)
            {
                // Preserve original CompletedAt when the user submits isCompleted=true repeatedly.
                if (!progress.IsCompleted || progress.CompletedAt is null)
                {
                    progress.CompletedAt = now;
                }
                progress.IsCompleted = true;
            }
            else
            {
                progress.IsCompleted = false;
                progress.CompletedAt = null;
            }
        }

        var publishedLessonIds = await db.Lessons
            .AsNoTracking()
            .Where(l => l.Chapter.CourseId == lessonInfo.CourseId && l.IsPublished)
            .Select(l => l.Id)
            .ToListAsync(ct);

        var otherCompletedCount = await db.LessonProgresses
            .AsNoTracking()
            .CountAsync(lp =>
                lp.UserId == userId &&
                lp.IsCompleted &&
                lp.LessonId != lessonId &&
                publishedLessonIds.Contains(lp.LessonId), ct);

        var currentCountsAsCompleted = request.IsCompleted && publishedLessonIds.Contains(lessonId);
        var totalCompleted = otherCompletedCount + (currentCountsAsCompleted ? 1 : 0);
        var progressPercent = CalculateProgressPercent(totalCompleted, publishedLessonIds.Count);

        if (enrollment is not null)
        {
            if (publishedLessonIds.Count > 0 && totalCompleted >= publishedLessonIds.Count)
            {
                enrollment.CompletedAt ??= now;
            }
            else
            {
                enrollment.CompletedAt = null;
            }
        }

        await db.SaveChangesAsync(ct);

        return new LessonProgressDto(
            progress.UserId,
            progress.LessonId,
            progress.IsCompleted,
            progress.CompletedAt,
            progress.LastAccessedAt,
            progressPercent);
    }

    public async Task<CourseProgressDto> GetCourseProgressAsync(
        Guid userId,
        bool isAdmin,
        Guid courseId,
        CancellationToken ct = default)
    {
        var courseExists = await db.Courses
            .AsNoTracking()
            .AnyAsync(c => c.Id == courseId && c.DeletedAt == null && (isAdmin || c.IsPublished), ct);

        if (!courseExists)
        {
            throw new NotFoundException("Không tìm thấy khóa học.", "COURSE_NOT_FOUND");
        }

        var enrollment = await db.Enrollments
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.UserId == userId && e.CourseId == courseId, ct);

        if (enrollment is null && !isAdmin)
        {
            throw new ForbiddenException(
                "Bạn chưa đăng ký khóa học này.",
                "FORBIDDEN_LESSON_ACCESS");
        }

        var totalLessons = await db.Lessons
            .AsNoTracking()
            .CountAsync(l => l.Chapter.CourseId == courseId && l.IsPublished, ct);

        var completedLessons = await db.LessonProgresses
            .AsNoTracking()
            .CountAsync(lp =>
                lp.UserId == userId &&
                lp.IsCompleted &&
                lp.Lesson.IsPublished &&
                lp.Lesson.Chapter.CourseId == courseId, ct);

        var progressPercent = CalculateProgressPercent(completedLessons, totalLessons);

        return new CourseProgressDto(
            courseId,
            totalLessons,
            completedLessons,
            progressPercent,
            enrollment?.CompletedAt);
    }

    private static int CalculateProgressPercent(int completedLessons, int totalLessons)
    {
        if (totalLessons <= 0)
        {
            return 0;
        }

        return Math.Clamp((int)Math.Round(completedLessons * 100.0 / totalLessons), 0, 100);
    }
}
