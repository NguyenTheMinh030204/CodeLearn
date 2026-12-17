using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using CodeLearn.Learning.Data;
using CodeLearn.Learning.DTOs.Client;
using CodeLearn.Learning.Entities;
using CodeLearn.Learning.Services.Admin;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Models;
using CodeLearn.Shared.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CodeLearn.Learning.Services.Client;

public sealed partial class LearningService(
    ILearningDbContext db,
    IRedisCacheService cache,
    IConfiguration configuration,
    ILogger<LearningService> logger,
    INotificationDispatcher notificationDispatcher) : ILearningService
{
    private const int MaxHeartbeatCreditSeconds = 20;
    private static readonly TimeSpan StudySessionTtl = TimeSpan.FromDays(7);
    private static readonly HttpClient YouTubeHttpClient = new() { Timeout = TimeSpan.FromSeconds(5) };

    private sealed record LessonStudySessionState(int AccumulatedSeconds, long LastHeartbeatUnixSeconds);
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
        var parsedSearch = CourseSearchHelper.Parse(query.Search);

        var coursesQuery = db.Courses
            .AsNoTracking()
            .Where(c => c.DeletedAt == null && c.IsPublished);

        if (query.CategoryId.HasValue)
        {
            coursesQuery = coursesQuery.Where(c => c.CategoryId == query.CategoryId.Value);
        }

        if (normalizedLevel is not null)
        {
            var levelLower = normalizedLevel.ToLowerInvariant();
            coursesQuery = coursesQuery.Where(c => c.Level.ToLower() == levelLower);
        }

        if (query.EnrolledOnly)
        {
            if (!currentUserId.HasValue)
            {
                return PaginatedResult<CourseListItemDto>.Create([], 0, query.Page, query.PageSize);
            }

            var uid = currentUserId.Value;
            coursesQuery = coursesQuery.Where(c => db.Enrollments.Any(e => e.UserId == uid && e.CourseId == c.Id));
        }

        int total;
        List<Guid>? rankedPageIds = null;

        if (parsedSearch is not null)
        {
            // Project only lightweight searchable fields to run accent-insensitive multi-token ranking without DB extensions.
            var candidates = await coursesQuery
                .Select(c => new
                {
                    c.Id,
                    c.Code,
                    c.Title,
                    c.Slug,
                    CategoryName = c.Category.Name,
                    c.Description,
                    c.CreatedAt
                })
                .ToListAsync(ct);

            var matched = new List<(Guid Id, int Rank, DateTimeOffset CreatedAt)>(candidates.Count);
            foreach (var candidate in candidates)
            {
                if (CourseSearchHelper.TryComputeRelevanceRank(
                    parsedSearch,
                    candidate.Code,
                    candidate.Title,
                    candidate.Slug,
                    candidate.CategoryName,
                    candidate.Description,
                    out var rank))
                {
                    matched.Add((candidate.Id, rank, candidate.CreatedAt));
                }
            }

            total = matched.Count;
            if (total == 0)
            {
                return PaginatedResult<CourseListItemDto>.Create([], 0, query.Page, query.PageSize);
            }

            rankedPageIds = matched
                .OrderBy(x => x.Rank)
                .ThenByDescending(x => x.CreatedAt)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(x => x.Id)
                .ToList();

            if (rankedPageIds.Count == 0)
            {
                return PaginatedResult<CourseListItemDto>.Create([], total, query.Page, query.PageSize);
            }
        }
        else
        {
            total = await coursesQuery.CountAsync(ct);
        }

        var pageSourceQuery = rankedPageIds is not null
            ? db.Courses.AsNoTracking().Where(c => rankedPageIds.Contains(c.Id))
            : coursesQuery
                .OrderByDescending(c => c.CreatedAt)
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize);

        var pageRows = await pageSourceQuery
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
                TotalDurationMinutes = c.Chapters
                    .SelectMany(ch => ch.Lessons)
                    .Where(l => l.IsPublished)
                    .Sum(l => l.DurationMinutes ?? 0),
                EnrolledCount = c.Enrollments.Count,
                AverageRating = c.Reviews.Any()
                    ? c.Reviews.Average(rv => (double)rv.Rating)
                    : (double?)null,
                RatingCount = c.Reviews.Count,
                c.CreatedAt,
                c.UpdatedAt
            })
            .ToListAsync(ct);

        if (rankedPageIds is not null)
        {
            var orderMap = rankedPageIds
                .Select((id, index) => (id, index))
                .ToDictionary(x => x.id, x => x.index);
            pageRows = pageRows.OrderBy(r => orderMap[r.Id]).ToList();
        }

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
                r.UpdatedAt,
                r.TotalDurationMinutes,
                r.EnrolledCount,
                r.AverageRating.HasValue ? Math.Round(r.AverageRating.Value, 1) : null,
                r.RatingCount);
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
                EnrolledCount = c.Enrollments.Count,
                AverageRating = c.Reviews.Any()
                    ? c.Reviews.Average(rv => (double)rv.Rating)
                    : (double?)null,
                RatingCount = c.Reviews.Count,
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
                                l.OrderIndex,
                                l.LessonType,
                                l.ProblemId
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

        var orderedCourseLessonIds = course.Chapters
            .SelectMany(ch => ch.Lessons)
            .Select(l => l.Id)
            .ToList();

        var lockedLessonIds = ComputeLockedLessonIds(
            orderedCourseLessonIds,
            completedLessonIds,
            bypassLock: !isEnrolled);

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
                    completedLessonIds.Contains(l.Id),
                    lockedLessonIds.Contains(l.Id),
                    l.LessonType,
                    l.ProblemId)).ToList()))
            .ToList();

        var totalLessons = chapters.Sum(ch => ch.Lessons.Count);
        var completedCount = chapters.Sum(ch => ch.Lessons.Count(l => l.IsCompleted));
        var progressPercent = CalculateProgressPercent(completedCount, totalLessons);
        var totalDurationMinutes = chapters.Sum(ch => ch.Lessons.Sum(l => l.DurationMinutes ?? 0));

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
            chapters,
            totalDurationMinutes,
            course.EnrolledCount,
            course.AverageRating.HasValue ? Math.Round(course.AverageRating.Value, 1) : null,
            course.RatingCount);
    }

    public async Task<CourseReviewsResponseDto> GetCourseReviewsAsync(
        Guid courseId,
        Guid? currentUserId,
        CancellationToken ct = default)
    {
        var courseExists = await db.Courses
            .AsNoTracking()
            .AnyAsync(c => c.Id == courseId && c.DeletedAt == null && c.IsPublished, ct);
        if (!courseExists)
        {
            throw new NotFoundException("Không tìm thấy khóa học.", "COURSE_NOT_FOUND");
        }

        var rows = await db.CourseReviews
            .AsNoTracking()
            .Where(r => r.CourseId == courseId)
            .OrderByDescending(r => r.UpdatedAt)
            .ToListAsync(ct);

        var userIds = rows.Select(r => r.UserId).Distinct().ToList();
        var userMap = await db.GetEnrolledLearnerSummariesAsync(userIds, ct);

        var reviews = rows.Select(r =>
        {
            var user = userMap.GetValueOrDefault(r.UserId);
            return new CourseReviewDto(
                r.Id,
                r.CourseId,
                r.UserId,
                user?.FullName ?? "Học viên",
                user?.AvatarUrl,
                r.Rating,
                r.Comment,
                r.CreatedAt,
                r.UpdatedAt,
                r.AdminReply,
                r.AdminRepliedAt);
        }).ToList();

        var ratingCount = reviews.Count;
        double? averageRating = ratingCount > 0
            ? Math.Round(reviews.Average(r => r.Rating), 1)
            : null;
        var myReview = currentUserId.HasValue
            ? reviews.FirstOrDefault(r => r.UserId == currentUserId.Value)
            : null;

        return new CourseReviewsResponseDto(averageRating, ratingCount, myReview, reviews);
    }

    public async Task<CourseReviewDto> UpsertCourseReviewAsync(
        Guid userId,
        Guid courseId,
        UpsertCourseReviewRequest request,
        CancellationToken ct = default)
    {
        if (request.Rating < 1 || request.Rating > 5)
        {
            throw new AppException("Số sao đánh giá phải từ 1 đến 5.", 400, "VALIDATION_ERROR");
        }

        var courseExists = await db.Courses
            .AsNoTracking()
            .AnyAsync(c => c.Id == courseId && c.DeletedAt == null && c.IsPublished, ct);
        if (!courseExists)
        {
            throw new NotFoundException("Không tìm thấy khóa học.", "COURSE_NOT_FOUND");
        }

        var isEnrolled = await db.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.UserId == userId && e.CourseId == courseId, ct);
        if (!isEnrolled)
        {
            throw new AppException("Bạn cần đăng ký khóa học trước khi gửi đánh giá.", 403, "FORBIDDEN");
        }

        var trimmedComment = string.IsNullOrWhiteSpace(request.Comment)
            ? null
            : request.Comment.Trim();
        if (trimmedComment is { Length: > 1000 })
        {
            throw new AppException("Nhận xét không được vượt quá 1000 ký tự.", 400, "VALIDATION_ERROR");
        }

        var now = DateTimeOffset.UtcNow;
        var existing = await db.CourseReviews
            .FirstOrDefaultAsync(r => r.CourseId == courseId && r.UserId == userId, ct);

        if (existing is null)
        {
            existing = new CourseReview
            {
                Id = Guid.NewGuid(),
                CourseId = courseId,
                UserId = userId,
                Rating = request.Rating,
                Comment = trimmedComment,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.CourseReviews.Add(existing);
        }
        else
        {
            existing.Rating = request.Rating;
            existing.Comment = trimmedComment;
            existing.UpdatedAt = now;
        }

        await db.SaveChangesAsync(ct);

        var userMap = await db.GetEnrolledLearnerSummariesAsync([userId], ct);
        var user = userMap.GetValueOrDefault(userId);

        return new CourseReviewDto(
            existing.Id,
            existing.CourseId,
            existing.UserId,
            user?.FullName ?? "Học viên",
            user?.AvatarUrl,
            existing.Rating,
            existing.Comment,
            existing.CreatedAt,
            existing.UpdatedAt,
            existing.AdminReply,
            existing.AdminRepliedAt);
    }

    public async Task<IReadOnlyList<FaqItemDto>> GetFaqsAsync(CancellationToken ct = default)
    {
        return await db.FaqItems
            .AsNoTracking()
            .Where(f => f.IsPublished)
            .OrderBy(f => f.DisplayOrder)
            .ThenBy(f => f.CreatedAt)
            .Select(f => new FaqItemDto(
                f.Id,
                f.Question,
                f.Answer,
                f.Category,
                f.DisplayOrder))
            .ToListAsync(ct);
    }

    public async Task<EnrollmentDto> EnrollCourseAsync(Guid userId, Guid courseId, CancellationToken ct = default)
    {
        var courseInfo = await db.Courses
            .AsNoTracking()
            .Where(c => c.Id == courseId && c.DeletedAt == null && c.IsPublished)
            .Select(c => new { c.Id, c.Title })
            .FirstOrDefaultAsync(ct);

        if (courseInfo is null)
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

        await notificationDispatcher.DispatchAsync(new NotificationMessage(
            userId,
            NotificationCategories.Learning,
            $"Đăng ký khóa học thành công: {courseInfo.Title}",
            "Bạn đã ghi danh vào khóa học. Hãy bắt đầu bài học đầu tiên để tích lũy kiến thức ngay nhé.",
            $"/app/courses/{courseInfo.Id}"), ct);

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
                l.LessonType,
                l.ProblemId,
                Chapter = new LessonChapterSummaryDto(l.Chapter.Id, l.Chapter.Title, l.Chapter.OrderIndex),
                CourseId = l.Chapter.CourseId,
                CourseCategoryId = l.Chapter.Course.CategoryId,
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
                        l.OrderIndex,
                        l.LessonType,
                        l.ProblemId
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

        var orderedLessonIds = courseChaptersRaw
            .SelectMany(ch => ch.Lessons)
            .Select(l => l.Id)
            .ToList();

        var lockedLessonIds = ComputeLockedLessonIds(
            orderedLessonIds,
            completedLessonIds,
            bypassLock: isAdmin);

        if (!isAdmin && lockedLessonIds.Contains(lessonId))
        {
            throw new ForbiddenException(
                "Bạn cần hoàn thành bài học trước đó để mở khóa bài học này.",
                "LESSON_LOCKED");
        }

        var now = DateTimeOffset.UtcNow;
        var isCompleted = completedLessonIds.Contains(lessonId);
        var minStudySeconds = isAdmin ? 0 : CalculateMinimumStudySeconds(lessonInfo.DurationMinutes);
        var remainingStudySeconds = 0;

        if (!isAdmin && !isCompleted)
        {
            var studyState = await LoadStudySessionAsync(userId, lessonId);
            var accumulated = studyState?.AccumulatedSeconds ?? 0;
            // Reset anchor timestamp on page open/reload so away time is never credited.
            await SaveStudySessionAsync(userId, lessonId, new LessonStudySessionState(accumulated, now.ToUnixTimeSeconds()));
            remainingStudySeconds = Math.Max(0, minStudySeconds - accumulated);
        }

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
                    completedLessonIds.Contains(l.Id),
                    lockedLessonIds.Contains(l.Id),
                    l.LessonType,
                    l.ProblemId)).ToList()))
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
                lessonInfo.LastEmbeddedAt,
                lessonInfo.LessonType,
                lessonInfo.ProblemId),
            lessonInfo.Chapter,
            new LessonCourseSummaryDto(
                lessonInfo.CourseId,
                lessonInfo.CourseCategoryId,
                lessonInfo.CourseTitle,
                lessonInfo.CourseSlug),
            isEnrolled,
            isCompleted,
            lessonInfo.Resources,
            relatedProblems,
            prevLessonId,
            nextLessonId,
            chapters,
            minStudySeconds,
            remainingStudySeconds);
    }

    public async Task<LessonHeartbeatDto> RecordLessonHeartbeatAsync(
        Guid userId,
        bool isAdmin,
        Guid lessonId,
        LessonHeartbeatRequest request,
        CancellationToken ct = default)
    {
        var lessonInfo = await db.Lessons
            .AsNoTracking()
            .Where(l => l.Id == lessonId && l.Chapter.Course.DeletedAt == null)
            .Select(l => new
            {
                l.Id,
                l.IsPublished,
                l.DurationMinutes,
                CourseId = l.Chapter.CourseId,
                CourseIsPublished = l.Chapter.Course.IsPublished
            })
            .FirstOrDefaultAsync(ct);

        if (lessonInfo is null || (!isAdmin && (!lessonInfo.IsPublished || !lessonInfo.CourseIsPublished)))
        {
            throw new NotFoundException("Không tìm thấy bài học.", "LESSON_NOT_FOUND");
        }

        if (isAdmin)
        {
            return new LessonHeartbeatDto(0, 0, 0);
        }

        var isEnrolled = await db.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.UserId == userId && e.CourseId == lessonInfo.CourseId, ct);

        if (!isEnrolled)
        {
            throw new ForbiddenException(
                "Bạn cần đăng ký khóa học trước khi học bài học này.",
                "FORBIDDEN_LESSON_ACCESS");
        }

        var minStudySeconds = CalculateMinimumStudySeconds(lessonInfo.DurationMinutes);
        var isCompleted = await db.LessonProgresses
            .AsNoTracking()
            .AnyAsync(lp => lp.UserId == userId && lp.LessonId == lessonId && lp.IsCompleted, ct);

        if (isCompleted)
        {
            return new LessonHeartbeatDto(minStudySeconds, minStudySeconds, 0);
        }

        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var state = await LoadStudySessionAsync(userId, lessonId);
        var accumulated = state?.AccumulatedSeconds ?? 0;

        if (state is not null && !request.IsResume)
        {
            var elapsed = nowUnix - state.LastHeartbeatUnixSeconds;
            if (elapsed > 0)
            {
                // Cap per-heartbeat credit to prevent away-time or tab-closed accumulation.
                var credit = (int)Math.Min(elapsed, MaxHeartbeatCreditSeconds);
                accumulated = Math.Min(minStudySeconds, accumulated + credit);
            }
        }

        await SaveStudySessionAsync(userId, lessonId, new LessonStudySessionState(accumulated, nowUnix));
        var remaining = Math.Max(0, minStudySeconds - accumulated);
        return new LessonHeartbeatDto(minStudySeconds, accumulated, remaining);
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
                l.DurationMinutes,
                CourseId = l.Chapter.CourseId,
                CourseTitle = l.Chapter.Course.Title,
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

        var publishedLessonIds = await db.Lessons
            .AsNoTracking()
            .Where(l => l.Chapter.CourseId == lessonInfo.CourseId && l.IsPublished)
            .OrderBy(l => l.Chapter.OrderIndex)
            .ThenBy(l => l.OrderIndex)
            .Select(l => l.Id)
            .ToListAsync(ct);

        var otherCompletedIds = (await db.LessonProgresses
            .AsNoTracking()
            .Where(lp =>
                lp.UserId == userId &&
                lp.IsCompleted &&
                lp.LessonId != lessonId &&
                publishedLessonIds.Contains(lp.LessonId))
            .Select(lp => lp.LessonId)
            .ToListAsync(ct))
            .ToHashSet();

        var now = DateTimeOffset.UtcNow;
        var progress = await db.LessonProgresses
            .FirstOrDefaultAsync(lp => lp.UserId == userId && lp.LessonId == lessonId, ct);

        if (!isAdmin && request.IsCompleted)
        {
            var completedSetForCheck = new HashSet<Guid>(otherCompletedIds);
            if (progress?.IsCompleted == true)
            {
                completedSetForCheck.Add(lessonId);
            }

            var lockedLessonIds = ComputeLockedLessonIds(
                publishedLessonIds,
                completedSetForCheck,
                bypassLock: false);

            if (lockedLessonIds.Contains(lessonId))
            {
                throw new ForbiddenException(
                    "Bạn cần hoàn thành bài học trước đó để mở khóa bài học này.",
                    "LESSON_LOCKED");
            }

            // Enforce minimum active study time (60% of lesson duration) tracked via Redis heartbeats.
            if (progress?.IsCompleted != true)
            {
                var minStudySeconds = CalculateMinimumStudySeconds(lessonInfo.DurationMinutes);
                var studyState = await LoadStudySessionAsync(userId, lessonId);
                var nowUnix = now.ToUnixTimeSeconds();
                var accumulated = studyState?.AccumulatedSeconds ?? 0;

                if (studyState is not null)
                {
                    var tailElapsed = nowUnix - studyState.LastHeartbeatUnixSeconds;
                    if (tailElapsed > 0)
                    {
                        accumulated = Math.Min(
                            minStudySeconds,
                            accumulated + (int)Math.Min(tailElapsed, MaxHeartbeatCreditSeconds));
                    }
                }

                var remainingSeconds = minStudySeconds - accumulated;
                if (remainingSeconds > 0)
                {
                    throw new AppException(
                        $"Bạn cần học tối thiểu 60% thời lượng bài học (còn {FormatDurationSeconds(remainingSeconds)}) trước khi đánh dấu hoàn thành.",
                        400,
                        "MIN_STUDY_TIME_NOT_MET");
                }
            }
        }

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
            if (request.IsCompleted)
            {
                progress.LastAccessedAt = now;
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

        var otherCompletedCount = otherCompletedIds.Count;

        var currentCountsAsCompleted = request.IsCompleted && publishedLessonIds.Contains(lessonId);
        var totalCompleted = otherCompletedCount + (currentCountsAsCompleted ? 1 : 0);
        var progressPercent = CalculateProgressPercent(totalCompleted, publishedLessonIds.Count);

        var courseJustCompleted = false;
        if (enrollment is not null)
        {
            if (publishedLessonIds.Count > 0 && totalCompleted >= publishedLessonIds.Count)
            {
                if (enrollment.CompletedAt is null)
                {
                    enrollment.CompletedAt = now;
                    courseJustCompleted = true;
                }
            }
            else
            {
                enrollment.CompletedAt = null;
            }
        }

        await db.SaveChangesAsync(ct);

        if (request.IsCompleted)
        {
            await cache.DeleteAsync(GetStudySessionKey(userId, lessonId));

            var notifications = new List<NotificationMessage>();
            if (courseJustCompleted)
            {
                notifications.Add(new NotificationMessage(
                    userId,
                    NotificationCategories.Learning,
                    $"Hoàn thành khóa học: {lessonInfo.CourseTitle}",
                    "Chúc mừng bạn đã hoàn thành 100% bài học trong khóa học này!",
                    $"/app/courses/{lessonInfo.CourseId}"));
            }

            var unlockedBadges = await db.EvaluateAndUnlockBadgesForLearningAsync(userId, ct);
            foreach (var badge in unlockedBadges)
            {
                notifications.Add(new NotificationMessage(
                    userId,
                    NotificationCategories.Achievement,
                    $"Mở khóa huy hiệu: {badge.Name}",
                    $"Chúc mừng bạn đã đạt được huy hiệu \"{badge.Name}\" ({badge.Code}). Xem chi tiết tại trang Thành tích.",
                    "/app/achievements"));
            }

            if (notifications.Count > 0)
            {
                await notificationDispatcher.DispatchManyAsync(notifications, ct);
            }
        }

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

    public async Task<IReadOnlyList<FeaturedVideoDto>> GetFeaturedVideosAsync(
        int limit = 8,
        CancellationToken ct = default)
    {
        var safeLimit = Math.Clamp(limit, 1, 24);

        var rows = await db.Lessons
            .AsNoTracking()
            .Where(l =>
                l.IsPublished &&
                !string.IsNullOrWhiteSpace(l.VideoUrl) &&
                l.Chapter.Course.IsPublished &&
                l.Chapter.Course.DeletedAt == null)
            .OrderByDescending(l => l.CreatedAt)
            .Take(safeLimit)
            .Select(l => new
            {
                l.Id,
                CourseId = l.Chapter.CourseId,
                l.Title,
                CourseTitle = l.Chapter.Course.Title,
                VideoUrl = l.VideoUrl!,
                l.DurationMinutes
            })
            .ToListAsync(ct);

        if (rows.Count == 0)
        {
            return [];
        }

        var videoIds = rows
            .Select(r => TryExtractYouTubeId(r.VideoUrl))
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .Cast<string>()
            .ToList();

        var statsMap = await FetchYouTubeStatsAsync(videoIds, ct);

        return rows.Select(r =>
        {
            var ytId = TryExtractYouTubeId(r.VideoUrl);
            var stats = ytId is not null && statsMap.TryGetValue(ytId, out var found) ? found : null;
            var fallbackDuration = r.DurationMinutes.HasValue && r.DurationMinutes.Value > 0
                ? $"{r.DurationMinutes.Value:00}:00"
                : "00:00";

            return new FeaturedVideoDto(
                r.Id,
                r.CourseId,
                r.Title,
                r.CourseTitle,
                r.VideoUrl,
                ytId is not null ? $"https://i.ytimg.com/vi/{ytId}/hqdefault.jpg" : null,
                stats?.DurationText ?? fallbackDuration,
                stats?.ViewCount,
                stats?.LikeCount,
                stats?.CommentCount);
        }).ToList();
    }

    private sealed record YouTubeVideoStats(
        string? DurationText,
        long? ViewCount,
        long? LikeCount,
        long? CommentCount);

    private async Task<Dictionary<string, YouTubeVideoStats>> FetchYouTubeStatsAsync(
        IReadOnlyList<string> videoIds,
        CancellationToken ct)
    {
        var result = new Dictionary<string, YouTubeVideoStats>(StringComparer.Ordinal);
        if (videoIds.Count == 0)
        {
            return result;
        }

        var apiKey = configuration["YouTube:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            logger.LogWarning("Chưa cấu hình YouTube:ApiKey nên bỏ qua lấy thống kê YouTube.");
            return result;
        }

        var missingIds = new List<string>();
        foreach (var id in videoIds)
        {
            try
            {
                var cached = await cache.GetAsync($"youtube:video:{id}");
                if (!string.IsNullOrWhiteSpace(cached))
                {
                    var parsed = JsonSerializer.Deserialize<YouTubeVideoStats>(cached);
                    if (parsed is not null)
                    {
                        result[id] = parsed;
                        continue;
                    }
                }
            }
            catch
            {
                // Redis unavailable: fall through to API fetch.
            }

            missingIds.Add(id);
        }

        if (missingIds.Count == 0)
        {
            return result;
        }

        try
        {
            var idsParam = Uri.EscapeDataString(string.Join(",", missingIds));
            var url = $"https://www.googleapis.com/youtube/v3/videos?part=statistics,contentDetails&id={idsParam}&key={Uri.EscapeDataString(apiKey)}";

            using var response = await YouTubeHttpClient.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                logger.LogWarning("YouTube API trả về {StatusCode}: {Body}", (int)response.StatusCode, body);
                return result;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

            if (!doc.RootElement.TryGetProperty("items", out var items))
            {
                return result;
            }

            foreach (var item in items.EnumerateArray())
            {
                var id = item.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
                if (string.IsNullOrWhiteSpace(id)) continue;

                string? durationText = null;
                if (item.TryGetProperty("contentDetails", out var details) &&
                    details.TryGetProperty("duration", out var durProp))
                {
                    durationText = FormatIsoDuration(durProp.GetString());
                }

                long? views = null;
                long? likes = null;
                long? comments = null;
                if (item.TryGetProperty("statistics", out var stats))
                {
                    views = ParseLongProp(stats, "viewCount");
                    likes = ParseLongProp(stats, "likeCount");
                    comments = ParseLongProp(stats, "commentCount");
                }

                var entry = new YouTubeVideoStats(durationText, views, likes, comments);
                result[id] = entry;

                try
                {
                    await cache.SetAsync($"youtube:video:{id}", JsonSerializer.Serialize(entry), TimeSpan.FromHours(6));
                }
                catch
                {
                    // Ignore cache write errors.
                }
            }
        }
        catch
        {
            // Ignore transient YouTube API failures so homepage remains available.
        }

        return result;
    }

    private static long? ParseLongProp(JsonElement obj, string propName)
    {
        if (!obj.TryGetProperty(propName, out var prop)) return null;
        return long.TryParse(prop.GetString(), out var value) ? value : null;
    }

    private static string? FormatIsoDuration(string? isoDuration)
    {
        if (string.IsNullOrWhiteSpace(isoDuration)) return null;
        try
        {
            var ts = XmlConvert.ToTimeSpan(isoDuration);
            return ts.TotalHours >= 1
                ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
                : $"{ts.Minutes:D2}:{ts.Seconds:D2}";
        }
        catch
        {
            return null;
        }
    }

    private static string? TryExtractYouTubeId(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var match = YouTubeIdRegex().Match(url);
        return match.Success ? match.Groups[1].Value : null;
    }

    [GeneratedRegex(@"(?:youtube\.com\/(?:watch\?v=|embed\/|shorts\/)|youtu\.be\/)([A-Za-z0-9_-]{11})", RegexOptions.IgnoreCase)]
    private static partial Regex YouTubeIdRegex();

    private static string GetStudySessionKey(Guid userId, Guid lessonId)
        => $"learning:study:{userId:N}:{lessonId:N}";

    private async Task<LessonStudySessionState?> LoadStudySessionAsync(Guid userId, Guid lessonId)
    {
        var raw = await cache.GetAsync(GetStudySessionKey(userId, lessonId));
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<LessonStudySessionState>(raw);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private Task SaveStudySessionAsync(Guid userId, Guid lessonId, LessonStudySessionState state)
    {
        var serialized = JsonSerializer.Serialize(state);
        return cache.SetAsync(GetStudySessionKey(userId, lessonId), serialized, StudySessionTtl);
    }

    private static HashSet<Guid> ComputeLockedLessonIds(
        IEnumerable<Guid> orderedLessonIds,
        HashSet<Guid> completedLessonIds,
        bool bypassLock)
    {
        var locked = new HashSet<Guid>();
        if (bypassLock)
        {
            return locked;
        }

        var previousAllCompleted = true;
        foreach (var id in orderedLessonIds)
        {
            var isCompleted = completedLessonIds.Contains(id);
            if (!previousAllCompleted && !isCompleted)
            {
                locked.Add(id);
            }

            if (!isCompleted)
            {
                previousAllCompleted = false;
            }
        }

        return locked;
    }

    private static int CalculateMinimumStudySeconds(int? durationMinutes)
    {
        var effectiveMinutes = durationMinutes is > 0 ? durationMinutes.Value : 1;
        return (int)Math.Ceiling(effectiveMinutes * 60 * 0.6);
    }

    private static string FormatDurationSeconds(int totalSeconds)
    {
        var clamped = Math.Max(0, totalSeconds);
        var minutes = clamped / 60;
        var seconds = clamped % 60;
        if (minutes > 0 && seconds > 0)
        {
            return $"{minutes} phút {seconds} giây";
        }
        if (minutes > 0)
        {
            return $"{minutes} phút";
        }
        return $"{seconds} giây";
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
