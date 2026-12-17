using System.Net.Http.Json;
using System.Text.Json;
using CodeLearn.Learning.Data;
using CodeLearn.Learning.DTOs.Admin;
using CodeLearn.Learning.DTOs.Client;
using CodeLearn.Learning.Entities;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Notifications;
using CodeLearn.Shared.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace CodeLearn.Learning.Services.Admin;

public sealed class AdminLearningService(
    ILearningDbContext db,
    IConfiguration configuration,
    IStorageService storageService,
    HttpClient httpClient,
    INotificationDispatcher notificationDispatcher) : IAdminLearningService
{
    private const int EmbeddingDimensions = 768;
    private const int MaxChunkChars = 1000;
    private const long MaxThumbnailSizeBytes = 5 * 1024 * 1024;
    // Offset used inside a transaction to avoid transient unique-index collisions while swapping/shifting order indices.
    private const int TempOrderOffset = 1_000_000;

    private static readonly Dictionary<string, string> AllowedThumbnailContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp"
    };

    // 2.8. Quản trị Danh mục
    public async Task<IReadOnlyList<AdminCategoryDto>> GetCategoriesAsync(CancellationToken ct = default)
    {
        return await db.Categories
            .AsNoTracking()
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Name)
            .Select(c => new AdminCategoryDto(
                c.Id,
                c.Code,
                c.Name,
                c.Description,
                c.DisplayOrder,
                c.Courses.Count(course => course.DeletedAt == null)))
            .ToListAsync(ct);
    }

    public async Task<AdminCategoryDto> CreateCategoryAsync(
        CreateCategoryRequest request,
        CancellationToken ct = default)
    {
        var code = LearningInputValidator.ValidateCategoryCode(request.Code);
        var name = LearningInputValidator.ValidateCategoryName(request.Name);
        var description = LearningInputValidator.ValidateOptionalDescription(request.Description);
        var displayOrder = LearningInputValidator.ValidateNonNegativeOrder(request.DisplayOrder);

        var duplicateCode = await db.Categories
            .AsNoTracking()
            .AnyAsync(c => c.Code == code, ct);
        if (duplicateCode)
        {
            throw new ConflictException($"Mã danh mục '{code}' đã tồn tại.", "DUPLICATE_CATEGORY_CODE");
        }

        var duplicateName = await db.Categories
            .AsNoTracking()
            .AnyAsync(c => c.Name.ToLower() == name.ToLower(), ct);
        if (duplicateName)
        {
            throw new ConflictException("Tên danh mục đã tồn tại.", "DUPLICATE_CATEGORY_NAME");
        }

        var category = new Category
        {
            Code = code,
            Name = name,
            Description = description,
            DisplayOrder = displayOrder
        };

        db.Categories.Add(category);
        await SaveWithUniqueConflictHandlingAsync($"Mã danh mục '{code}' đã tồn tại.", "DUPLICATE_CATEGORY_CODE", ct);

        return new AdminCategoryDto(
            category.Id,
            category.Code,
            category.Name,
            category.Description,
            category.DisplayOrder,
            0);
    }

    public async Task<AdminCategoryDto> UpdateCategoryAsync(
        Guid categoryId,
        UpdateCategoryRequest request,
        CancellationToken ct = default)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == categoryId, ct)
            ?? throw new NotFoundException("Không tìm thấy danh mục.", "CATEGORY_NOT_FOUND");

        var name = LearningInputValidator.ValidateCategoryName(request.Name);
        var description = LearningInputValidator.ValidateOptionalDescription(request.Description);
        var displayOrder = LearningInputValidator.ValidateNonNegativeOrder(request.DisplayOrder);

        var duplicateName = await db.Categories
            .AsNoTracking()
            .AnyAsync(c => c.Id != categoryId && c.Name.ToLower() == name.ToLower(), ct);

        if (duplicateName)
        {
            throw new ConflictException("Tên danh mục đã tồn tại.", "DUPLICATE_CATEGORY_NAME");
        }

        category.Name = name;
        category.Description = description;
        category.DisplayOrder = displayOrder;

        await db.SaveChangesAsync(ct);

        var courseCount = await db.Courses
            .AsNoTracking()
            .CountAsync(c => c.CategoryId == categoryId && c.DeletedAt == null, ct);

        return new AdminCategoryDto(
            category.Id,
            category.Code,
            category.Name,
            category.Description,
            category.DisplayOrder,
            courseCount);
    }

    public async Task DeleteCategoryAsync(Guid categoryId, CancellationToken ct = default)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == categoryId, ct)
            ?? throw new NotFoundException("Không tìm thấy danh mục.", "CATEGORY_NOT_FOUND");

        var hasCourses = await db.Courses.AsNoTracking().AnyAsync(c => c.CategoryId == categoryId, ct);
        if (hasCourses)
        {
            throw new ConflictException(
                "Không thể xóa danh mục đang có khóa học tham chiếu.",
                "CATEGORY_HAS_COURSES");
        }

        var hasProblems = await db.CategoryHasProblemsAsync(categoryId, ct);
        if (hasProblems)
        {
            throw new ConflictException(
                "Không thể xóa danh mục đang có bài tập lập trình tham chiếu.",
                "CATEGORY_HAS_PROBLEMS");
        }

        db.Categories.Remove(category);
        await db.SaveChangesAsync(ct);
    }

    // 2.9. Quản trị Khóa học
    public async Task<IReadOnlyList<AdminCourseDto>> GetCoursesAsync(
        AdminCourseFilterQuery query,
        CancellationToken ct = default)
    {
        var coursesQuery = db.Courses.AsNoTracking();

        if (!query.IncludeDeleted)
        {
            coursesQuery = coursesQuery.Where(c => c.DeletedAt == null);
        }

        var parsedSearch = CourseSearchHelper.Parse(query.Search);

        if (query.CategoryId.HasValue)
        {
            coursesQuery = coursesQuery.Where(c => c.CategoryId == query.CategoryId.Value);
        }

        var rows = await coursesQuery
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new AdminCourseDto(
                c.Id,
                c.CategoryId,
                c.Category.Name,
                c.Code,
                c.Title,
                c.Slug,
                c.Description,
                c.ThumbnailUrl,
                c.Level,
                c.IsPublished,
                c.Chapters.Count,
                c.Chapters.SelectMany(ch => ch.Lessons).Count(),
                c.Enrollments.Count,
                c.CreatedAt,
                c.UpdatedAt,
                c.DeletedAt))
            .ToListAsync(ct);

        if (parsedSearch is null)
        {
            return rows;
        }

        return rows
            .Select(c => (
                Course: c,
                Matched: CourseSearchHelper.TryComputeRelevanceRank(
                    parsedSearch,
                    c.Code,
                    c.Title,
                    c.Slug,
                    c.CategoryName,
                    c.Description,
                    out var rank),
                Rank: rank))
            .Where(x => x.Matched)
            .OrderBy(x => x.Rank)
            .ThenByDescending(x => x.Course.CreatedAt)
            .Select(x => x.Course)
            .ToList();
    }

    public async Task<AdminCourseDto> CreateCourseAsync(
        Guid adminUserId,
        UpsertCourseRequest request,
        CancellationToken ct = default)
    {
        var (categoryName, code, title, slug, description, thumbnailUrl, level) =
            await ValidateCourseRequestAsync(null, request, ct);

        var course = new Course
        {
            CategoryId = request.CategoryId,
            Code = code,
            Title = title,
            Slug = slug,
            Description = description,
            ThumbnailUrl = thumbnailUrl,
            Level = level,
            IsPublished = request.IsPublished,
            CreatedBy = adminUserId
        };

        db.Courses.Add(course);
        await SaveWithUniqueConflictHandlingAsync("Mã khóa học hoặc slug đã tồn tại.", "DUPLICATE_COURSE", ct);

        return new AdminCourseDto(
            course.Id,
            course.CategoryId,
            categoryName,
            course.Code,
            course.Title,
            course.Slug,
            course.Description,
            course.ThumbnailUrl,
            course.Level,
            course.IsPublished,
            0,
            0,
            0,
            course.CreatedAt,
            course.UpdatedAt,
            course.DeletedAt);
    }

    public async Task<AdminCourseDto> UpdateCourseAsync(
        Guid courseId,
        UpsertCourseRequest request,
        CancellationToken ct = default)
    {
        var course = await db.Courses.FirstOrDefaultAsync(c => c.Id == courseId, ct)
            ?? throw new NotFoundException("Không tìm thấy khóa học.", "COURSE_NOT_FOUND");

        var (categoryName, code, title, slug, description, thumbnailUrl, level) =
            await ValidateCourseRequestAsync(courseId, request, ct);

        course.CategoryId = request.CategoryId;
        course.Code = code;
        course.Title = title;
        course.Slug = slug;
        course.Description = description;
        course.ThumbnailUrl = thumbnailUrl;
        course.Level = level;
        course.IsPublished = request.IsPublished;

        await SaveWithUniqueConflictHandlingAsync("Mã khóa học hoặc slug đã tồn tại.", "DUPLICATE_COURSE", ct);

        var stats = await db.Courses
            .AsNoTracking()
            .Where(c => c.Id == courseId)
            .Select(c => new
            {
                ChapterCount = c.Chapters.Count,
                LessonCount = c.Chapters.SelectMany(ch => ch.Lessons).Count(),
                EnrolledCount = c.Enrollments.Count
            })
            .FirstAsync(ct);

        return new AdminCourseDto(
            course.Id,
            course.CategoryId,
            categoryName,
            course.Code,
            course.Title,
            course.Slug,
            course.Description,
            course.ThumbnailUrl,
            course.Level,
            course.IsPublished,
            stats.ChapterCount,
            stats.LessonCount,
            stats.EnrolledCount,
            course.CreatedAt,
            course.UpdatedAt,
            course.DeletedAt);
    }

    public async Task<AdminCourseDto> UpdateCoursePublishAsync(Guid courseId, bool isPublished, CancellationToken ct = default)
    {
        var course = await db.Courses.FirstOrDefaultAsync(c => c.Id == courseId && c.DeletedAt == null, ct)
            ?? throw new NotFoundException("Không tìm thấy khóa học.", "COURSE_NOT_FOUND");

        course.IsPublished = isPublished;
        await db.SaveChangesAsync(ct);

        return await MapAdminCourseByIdAsync(courseId, ct);
    }

    public async Task SoftDeleteCourseAsync(Guid courseId, CancellationToken ct = default)
    {
        var course = await db.Courses.FirstOrDefaultAsync(c => c.Id == courseId, ct)
            ?? throw new NotFoundException("Không tìm thấy khóa học.", "COURSE_NOT_FOUND");

        if (course.DeletedAt is null)
        {
            course.DeletedAt = DateTimeOffset.UtcNow;
            course.IsPublished = false;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<AdminCourseDto> RestoreCourseAsync(Guid courseId, CancellationToken ct = default)
    {
        var course = await db.Courses.FirstOrDefaultAsync(c => c.Id == courseId, ct)
            ?? throw new NotFoundException("Không tìm thấy khóa học.", "COURSE_NOT_FOUND");

        if (course.DeletedAt is not null)
        {
            course.DeletedAt = null;
            await db.SaveChangesAsync(ct);
        }

        return await MapAdminCourseByIdAsync(courseId, ct);
    }

    public async Task<IReadOnlyList<AdminCourseEnrollmentDto>> GetCourseEnrollmentsAsync(
        Guid courseId,
        AdminCourseEnrollmentFilterQuery query,
        CancellationToken ct = default)
    {
        var courseExists = await db.Courses.AsNoTracking().AnyAsync(c => c.Id == courseId, ct);
        if (!courseExists)
        {
            throw new NotFoundException("Không tìm thấy khóa học.", "COURSE_NOT_FOUND");
        }

        var enrollmentsQuery = db.Enrollments
            .AsNoTracking()
            .Where(e => e.CourseId == courseId);

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var normalizedStatus = query.Status.Trim().ToLowerInvariant();
            if (normalizedStatus == "completed")
            {
                enrollmentsQuery = enrollmentsQuery.Where(e => e.CompletedAt != null);
            }
            else if (normalizedStatus == "in_progress")
            {
                enrollmentsQuery = enrollmentsQuery.Where(e => e.CompletedAt == null);
            }
        }

        var enrollments = await enrollmentsQuery
            .OrderByDescending(e => e.EnrolledAt)
            .ToListAsync(ct);

        if (enrollments.Count == 0)
        {
            return [];
        }

        var userIds = enrollments.Select(e => e.UserId).Distinct().ToList();
        var userMap = await db.GetEnrolledLearnerSummariesAsync(userIds, ct);

        var totalLessons = await db.Lessons
            .AsNoTracking()
            .CountAsync(l => l.IsPublished && l.Chapter.CourseId == courseId, ct);

        var completedCounts = await db.LessonProgresses
            .AsNoTracking()
            .Where(lp =>
                lp.IsCompleted &&
                lp.Lesson.IsPublished &&
                lp.Lesson.Chapter.CourseId == courseId &&
                userIds.Contains(lp.UserId))
            .GroupBy(lp => lp.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var completedMap = completedCounts.ToDictionary(x => x.UserId, x => x.Count);

        var search = query.Search?.Trim();
        var items = new List<AdminCourseEnrollmentDto>(enrollments.Count);

        foreach (var e in enrollments)
        {
            userMap.TryGetValue(e.UserId, out var learner);
            var fullName = learner?.FullName ?? "Người dùng";
            var email = learner?.Email ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(search) &&
                !fullName.Contains(search, StringComparison.OrdinalIgnoreCase) &&
                !email.Contains(search, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var completedLessons = completedMap.GetValueOrDefault(e.UserId, 0);
            var progressPercent = totalLessons > 0
                ? (int)Math.Round(completedLessons * 100.0 / totalLessons, MidpointRounding.AwayFromZero)
                : 0;

            items.Add(new AdminCourseEnrollmentDto(
                e.UserId,
                fullName,
                email,
                learner?.AvatarUrl,
                e.EnrolledAt,
                e.CompletedAt,
                completedLessons,
                totalLessons,
                Math.Clamp(progressPercent, 0, 100)));
        }

        return items;
    }

    private async Task<AdminCourseDto> MapAdminCourseByIdAsync(Guid courseId, CancellationToken ct)
    {
        return await db.Courses
            .AsNoTracking()
            .Where(c => c.Id == courseId)
            .Select(c => new AdminCourseDto(
                c.Id,
                c.CategoryId,
                c.Category.Name,
                c.Code,
                c.Title,
                c.Slug,
                c.Description,
                c.ThumbnailUrl,
                c.Level,
                c.IsPublished,
                c.Chapters.Count,
                c.Chapters.SelectMany(ch => ch.Lessons).Count(),
                c.Enrollments.Count,
                c.CreatedAt,
                c.UpdatedAt,
                c.DeletedAt))
            .FirstAsync(ct);
    }

    // 2.10. Quản trị Chương học
    public async Task<IReadOnlyList<AdminChapterDto>> GetChaptersAsync(Guid? courseId, CancellationToken ct = default)
    {
        var chaptersQuery = db.Chapters
            .AsNoTracking()
            .Where(ch => ch.Course.DeletedAt == null);

        if (courseId.HasValue)
        {
            chaptersQuery = chaptersQuery.Where(ch => ch.CourseId == courseId.Value);
        }

        return await chaptersQuery
            .OrderBy(ch => ch.Course.Title)
            .ThenBy(ch => ch.OrderIndex)
            .Select(ch => new AdminChapterDto(
                ch.Id,
                ch.CourseId,
                ch.Course.Title,
                ch.Title,
                ch.Description,
                ch.OrderIndex,
                ch.Lessons.Count,
                ch.CreatedAt,
                ch.UpdatedAt))
            .ToListAsync(ct);
    }

    public async Task<AdminChapterDto> CreateChapterAsync(UpsertChapterRequest request, CancellationToken ct = default)
    {
        var (courseTitle, title, description, orderIndex) =
            await ValidateChapterRequestAsync(request, ct);

        var chapter = new Chapter
        {
            CourseId = request.CourseId,
            Title = title,
            Description = description,
            OrderIndex = orderIndex
        };

        var hasConflict = await db.Chapters
            .AsNoTracking()
            .AnyAsync(ch => ch.CourseId == request.CourseId && ch.OrderIndex == orderIndex, ct);

        if (!hasConflict)
        {
            db.Chapters.Add(chapter);
            await SaveWithUniqueConflictHandlingAsync(
                "Thứ tự chương (orderIndex) đã tồn tại trong khóa học này.",
                "DUPLICATE_ORDER_INDEX",
                ct);
        }
        else
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await ShiftChaptersFromOrderAsync(request.CourseId, orderIndex, excludeChapterId: null, ct);
            db.Chapters.Add(chapter);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        return new AdminChapterDto(
            chapter.Id,
            chapter.CourseId,
            courseTitle,
            chapter.Title,
            chapter.Description,
            chapter.OrderIndex,
            0,
            chapter.CreatedAt,
            chapter.UpdatedAt);
    }

    public async Task<AdminChapterDto> UpdateChapterAsync(
        Guid chapterId,
        UpsertChapterRequest request,
        CancellationToken ct = default)
    {
        var chapter = await db.Chapters.FirstOrDefaultAsync(ch => ch.Id == chapterId, ct)
            ?? throw new NotFoundException("Không tìm thấy chương học.", "CHAPTER_NOT_FOUND");

        var (courseTitle, title, description, orderIndex) =
            await ValidateChapterRequestAsync(request, ct);

        var sameCourse = chapter.CourseId == request.CourseId;
        var oldOrderIndex = chapter.OrderIndex;

        chapter.Title = title;
        chapter.Description = description;

        if (sameCourse && oldOrderIndex == orderIndex)
        {
            await db.SaveChangesAsync(ct);
        }
        else if (sameCourse)
        {
            var conflictingChapter = await db.Chapters
                .FirstOrDefaultAsync(ch =>
                    ch.CourseId == request.CourseId &&
                    ch.OrderIndex == orderIndex &&
                    ch.Id != chapterId, ct);

            if (conflictingChapter is null)
            {
                chapter.OrderIndex = orderIndex;
                await db.SaveChangesAsync(ct);
            }
            else
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                conflictingChapter.OrderIndex = oldOrderIndex + TempOrderOffset;
                await db.SaveChangesAsync(ct);

                chapter.OrderIndex = orderIndex;
                await db.SaveChangesAsync(ct);

                conflictingChapter.OrderIndex = oldOrderIndex;
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
        }
        else
        {
            var hasConflict = await db.Chapters
                .AsNoTracking()
                .AnyAsync(ch => ch.CourseId == request.CourseId && ch.OrderIndex == orderIndex, ct);

            if (!hasConflict)
            {
                chapter.CourseId = request.CourseId;
                chapter.OrderIndex = orderIndex;
                await db.SaveChangesAsync(ct);
            }
            else
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                await ShiftChaptersFromOrderAsync(request.CourseId, orderIndex, excludeChapterId: chapterId, ct);
                chapter.CourseId = request.CourseId;
                chapter.OrderIndex = orderIndex;
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
        }

        var lessonCount = await db.Lessons.AsNoTracking().CountAsync(l => l.ChapterId == chapterId, ct);

        return new AdminChapterDto(
            chapter.Id,
            chapter.CourseId,
            courseTitle,
            chapter.Title,
            chapter.Description,
            chapter.OrderIndex,
            lessonCount,
            chapter.CreatedAt,
            chapter.UpdatedAt);
    }

    public async Task DeleteChapterAsync(Guid chapterId, CancellationToken ct = default)
    {
        var chapter = await db.Chapters.FirstOrDefaultAsync(ch => ch.Id == chapterId, ct)
            ?? throw new NotFoundException("Không tìm thấy chương học.", "CHAPTER_NOT_FOUND");

        var hasLessons = await db.Lessons.AsNoTracking().AnyAsync(l => l.ChapterId == chapterId, ct);
        if (hasLessons)
        {
            throw new ConflictException(
                "Không thể xóa chương đang chứa bài học. Vui lòng xóa hoặc chuyển các bài học trước.",
                "CHAPTER_HAS_LESSONS");
        }

        db.Chapters.Remove(chapter);
        await db.SaveChangesAsync(ct);
    }

    // 2.11. Quản trị Bài học
    public async Task<IReadOnlyList<AdminLessonDto>> GetLessonsAsync(Guid? chapterId, CancellationToken ct = default)
    {
        var lessonsQuery = db.Lessons
            .AsNoTracking()
            .Where(l => l.Chapter.Course.DeletedAt == null);

        if (chapterId.HasValue)
        {
            lessonsQuery = lessonsQuery.Where(l => l.ChapterId == chapterId.Value);
        }

        return await lessonsQuery
            .OrderBy(l => l.Chapter.Course.Title)
            .ThenBy(l => l.Chapter.OrderIndex)
            .ThenBy(l => l.OrderIndex)
            .Select(l => new AdminLessonDto(
                l.Id,
                l.ChapterId,
                l.Chapter.Title,
                l.Chapter.CourseId,
                l.Chapter.Course.Title,
                l.Title,
                l.Slug,
                l.ContentMarkdown,
                l.VideoUrl,
                l.DurationMinutes,
                l.OrderIndex,
                l.IsPublished,
                l.EmbeddingStatus,
                l.LastEmbeddedAt,
                l.CreatedAt,
                l.UpdatedAt,
                l.LessonType,
                l.ProblemId))
            .ToListAsync(ct);
    }

    public async Task<AdminLessonDto> CreateLessonAsync(UpsertLessonRequest request, CancellationToken ct = default)
    {
        var (chapterInfo, title, slug, contentMarkdown, videoUrl, durationMinutes, orderIndex) =
            await ValidateLessonRequestAsync(null, request, ct);

        var (lessonType, problemId) = await ValidateLessonTypeAndProblemAsync(request, ct);

        if (request.InsertAfterLessonId.HasValue)
        {
            var afterOrder = await db.Lessons
                .AsNoTracking()
                .Where(l => l.Id == request.InsertAfterLessonId.Value && l.ChapterId == request.ChapterId)
                .Select(l => (int?)l.OrderIndex)
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Không tìm thấy bài học mốc để chèn phía sau.", "LESSON_NOT_FOUND");
            orderIndex = afterOrder + 1;
        }

        var lesson = new Lesson
        {
            ChapterId = request.ChapterId,
            Title = title,
            Slug = slug,
            ContentMarkdown = contentMarkdown,
            VideoUrl = videoUrl,
            DurationMinutes = durationMinutes,
            OrderIndex = orderIndex,
            LessonType = lessonType,
            ProblemId = problemId,
            IsPublished = request.IsPublished,
            EmbeddingStatus = "Pending",
            LastEmbeddedAt = null
        };

        var hasConflict = await db.Lessons
            .AsNoTracking()
            .AnyAsync(l => l.ChapterId == request.ChapterId && l.OrderIndex == orderIndex, ct);

        if (!hasConflict)
        {
            db.Lessons.Add(lesson);
            await SaveWithUniqueConflictHandlingAsync(
                "Thứ tự bài học (orderIndex) đã tồn tại trong chương này.",
                "DUPLICATE_ORDER_INDEX",
                ct);
        }
        else
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await ShiftLessonsFromOrderAsync(request.ChapterId, orderIndex, excludeLessonId: null, ct);
            db.Lessons.Add(lesson);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        if (lesson.IsPublished)
        {
            await NotifyEnrolledLearnersNewLessonAsync(
                chapterInfo.CourseId,
                chapterInfo.CourseTitle,
                lesson.Id,
                lesson.Title,
                ct);
        }

        return new AdminLessonDto(
            lesson.Id,
            lesson.ChapterId,
            chapterInfo.ChapterTitle,
            chapterInfo.CourseId,
            chapterInfo.CourseTitle,
            lesson.Title,
            lesson.Slug,
            lesson.ContentMarkdown,
            lesson.VideoUrl,
            lesson.DurationMinutes,
            lesson.OrderIndex,
            lesson.IsPublished,
            lesson.EmbeddingStatus,
            lesson.LastEmbeddedAt,
            lesson.CreatedAt,
            lesson.UpdatedAt,
            lesson.LessonType,
            lesson.ProblemId);
    }

    public async Task<AdminLessonDto> UpdateLessonAsync(
        Guid lessonId,
        UpsertLessonRequest request,
        CancellationToken ct = default)
    {
        var lesson = await db.Lessons.FirstOrDefaultAsync(l => l.Id == lessonId, ct)
            ?? throw new NotFoundException("Không tìm thấy bài học.", "LESSON_NOT_FOUND");

        var (chapterInfo, title, slug, contentMarkdown, videoUrl, durationMinutes, orderIndex) =
            await ValidateLessonRequestAsync(lessonId, request, ct);

        var contentChanged = !string.Equals(lesson.ContentMarkdown, contentMarkdown, StringComparison.Ordinal);
        var sameChapter = lesson.ChapterId == request.ChapterId;
        var oldOrderIndex = lesson.OrderIndex;

        var (lessonType, problemId) = await ValidateLessonTypeAndProblemAsync(request, ct);

        lesson.Title = title;
        lesson.Slug = slug;
        lesson.ContentMarkdown = contentMarkdown;
        lesson.VideoUrl = videoUrl;
        lesson.DurationMinutes = durationMinutes;
        lesson.LessonType = lessonType;
        lesson.ProblemId = problemId;
        lesson.IsPublished = request.IsPublished;

        if (contentChanged)
        {
            lesson.EmbeddingStatus = "Pending";
        }

        if (sameChapter && oldOrderIndex == orderIndex)
        {
            await db.SaveChangesAsync(ct);
        }
        else if (sameChapter)
        {
            var conflictingLesson = await db.Lessons
                .FirstOrDefaultAsync(l =>
                    l.ChapterId == request.ChapterId &&
                    l.OrderIndex == orderIndex &&
                    l.Id != lessonId, ct);

            if (conflictingLesson is null)
            {
                lesson.OrderIndex = orderIndex;
                await db.SaveChangesAsync(ct);
            }
            else
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                conflictingLesson.OrderIndex = oldOrderIndex + TempOrderOffset;
                await db.SaveChangesAsync(ct);

                lesson.OrderIndex = orderIndex;
                await db.SaveChangesAsync(ct);

                conflictingLesson.OrderIndex = oldOrderIndex;
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
        }
        else
        {
            var hasConflict = await db.Lessons
                .AsNoTracking()
                .AnyAsync(l => l.ChapterId == request.ChapterId && l.OrderIndex == orderIndex, ct);

            if (!hasConflict)
            {
                lesson.ChapterId = request.ChapterId;
                lesson.OrderIndex = orderIndex;
                await db.SaveChangesAsync(ct);
            }
            else
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                await ShiftLessonsFromOrderAsync(request.ChapterId, orderIndex, excludeLessonId: lessonId, ct);
                lesson.ChapterId = request.ChapterId;
                lesson.OrderIndex = orderIndex;
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
        }

        return new AdminLessonDto(
            lesson.Id,
            lesson.ChapterId,
            chapterInfo.ChapterTitle,
            chapterInfo.CourseId,
            chapterInfo.CourseTitle,
            lesson.Title,
            lesson.Slug,
            lesson.ContentMarkdown,
            lesson.VideoUrl,
            lesson.DurationMinutes,
            lesson.OrderIndex,
            lesson.IsPublished,
            lesson.EmbeddingStatus,
            lesson.LastEmbeddedAt,
            lesson.CreatedAt,
            lesson.UpdatedAt,
            lesson.LessonType,
            lesson.ProblemId);
    }

    public async Task<AdminLessonDto> UpdateLessonPublishAsync(Guid lessonId, bool isPublished, CancellationToken ct = default)
    {
        var lesson = await db.Lessons
            .Include(l => l.Chapter)
                .ThenInclude(ch => ch.Course)
            .FirstOrDefaultAsync(l => l.Id == lessonId && l.Chapter.Course.DeletedAt == null, ct)
            ?? throw new NotFoundException("Không tìm thấy bài học.", "LESSON_NOT_FOUND");

        var wasPublished = lesson.IsPublished;
        lesson.IsPublished = isPublished;
        await db.SaveChangesAsync(ct);

        if (!wasPublished && isPublished && lesson.Chapter.Course.IsPublished)
        {
            await NotifyEnrolledLearnersNewLessonAsync(
                lesson.Chapter.CourseId,
                lesson.Chapter.Course.Title,
                lesson.Id,
                lesson.Title,
                ct);
        }

        return await db.Lessons
            .AsNoTracking()
            .Where(l => l.Id == lessonId)
            .Select(l => new AdminLessonDto(
                l.Id,
                l.ChapterId,
                l.Chapter.Title,
                l.Chapter.CourseId,
                l.Chapter.Course.Title,
                l.Title,
                l.Slug,
                l.ContentMarkdown,
                l.VideoUrl,
                l.DurationMinutes,
                l.OrderIndex,
                l.IsPublished,
                l.EmbeddingStatus,
                l.LastEmbeddedAt,
                l.CreatedAt,
                l.UpdatedAt,
                l.LessonType,
                l.ProblemId))
            .FirstAsync(ct);
    }

    public async Task DeleteLessonAsync(Guid lessonId, CancellationToken ct = default)
    {
        var lesson = await db.Lessons.FirstOrDefaultAsync(l => l.Id == lessonId, ct)
            ?? throw new NotFoundException("Không tìm thấy bài học.", "LESSON_NOT_FOUND");

        var hasProgress = await db.LessonProgresses.AsNoTracking().AnyAsync(lp => lp.LessonId == lessonId, ct);
        if (hasProgress)
        {
            throw new ConflictException(
                "Không thể xóa bài học đã có lịch sử tiến độ học tập. Hãy chuyển bài học sang trạng thái ẩn (isPublished = false).",
                "LESSON_HAS_PROGRESS");
        }

        var hasProblems = await db.HasRelatedProblemsAsync(lessonId, ct);
        if (hasProblems)
        {
            throw new ConflictException(
                "Không thể xóa bài học đang liên kết với bài tập lập trình.",
                "LESSON_HAS_PROBLEMS");
        }

        db.Lessons.Remove(lesson);
        await db.SaveChangesAsync(ct);
    }

    // 2.12. Đồng bộ Embedding RAG bài học
    public async Task<LessonEmbedResponse> EmbedLessonAsync(Guid lessonId, CancellationToken ct = default)
    {
        var lesson = await db.Lessons.FirstOrDefaultAsync(l => l.Id == lessonId && l.Chapter.Course.DeletedAt == null, ct)
            ?? throw new NotFoundException("Không tìm thấy bài học.", "LESSON_NOT_FOUND");

        if (string.IsNullOrWhiteSpace(lesson.ContentMarkdown))
        {
            throw new AppException("Nội dung bài học trống, không thể đồng bộ Embedding.", 400, "VALIDATION_ERROR");
        }

        var apiKey = configuration["AI:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            // Do not fake Synced or delete existing embeddings when provider credentials are missing.
            throw new AppException(
                "Chưa cấu hình dịch vụ AI Embedding (AI:ApiKey). Không thể đồng bộ vector bài học.",
                503,
                "EMBEDDING_SERVICE_UNAVAILABLE");
        }

        var chunks = SplitMarkdownIntoChunks(lesson.ContentMarkdown, MaxChunkChars);
        if (chunks.Count == 0)
        {
            throw new AppException("Không có nội dung hợp lệ để cắt chunk Embedding.", 400, "VALIDATION_ERROR");
        }

        var model = configuration["AI:EmbeddingModel"] ?? "text-embedding-004";
        var baseUrl = (configuration["AI:EmbeddingApiUrl"]
            ?? $"https://generativelanguage.googleapis.com/v1beta/models/{model}:embedContent").Trim();

        var vectors = new List<(int ChunkIndex, string ChunkContent, float[] Embedding)>(chunks.Count);

        for (var i = 0; i < chunks.Count; i++)
        {
            var vector = await RequestEmbeddingVectorAsync(baseUrl, apiKey, chunks[i], ct);
            vectors.Add((i, chunks[i], vector));
        }

        await db.ReplaceLessonEmbeddingsAsync(lessonId, vectors, ct);

        var now = DateTimeOffset.UtcNow;
        lesson.EmbeddingStatus = "Synced";
        lesson.LastEmbeddedAt = now;
        await db.SaveChangesAsync(ct);

        return new LessonEmbedResponse(lesson.Id, lesson.EmbeddingStatus, vectors.Count, now);
    }

    // 2.13. Quản trị Tài liệu đính kèm
    public async Task<IReadOnlyList<AdminLearningResourceDto>> GetResourcesAsync(Guid? lessonId, CancellationToken ct = default)
    {
        var resourcesQuery = db.LearningResources
            .AsNoTracking()
            .Where(r => r.Lesson.Chapter.Course.DeletedAt == null);

        if (lessonId.HasValue)
        {
            resourcesQuery = resourcesQuery.Where(r => r.LessonId == lessonId.Value);
        }

        return await resourcesQuery
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new AdminLearningResourceDto(
                r.Id,
                r.LessonId,
                r.Lesson.Title,
                r.Title,
                r.ResourceType,
                r.Url,
                r.FileSizeBytes,
                r.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<AdminLearningResourceDto> CreateResourceAsync(
        UpsertResourceRequest request,
        CancellationToken ct = default)
    {
        var (lessonTitle, title, resourceType, url, fileSizeBytes) = await ValidateResourceRequestAsync(request, ct);

        var resource = new LearningResource
        {
            LessonId = request.LessonId,
            Title = title,
            ResourceType = resourceType,
            Url = url,
            FileSizeBytes = fileSizeBytes,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.LearningResources.Add(resource);
        await db.SaveChangesAsync(ct);

        return new AdminLearningResourceDto(
            resource.Id,
            resource.LessonId,
            lessonTitle,
            resource.Title,
            resource.ResourceType,
            resource.Url,
            resource.FileSizeBytes,
            resource.CreatedAt);
    }

    public async Task<AdminLearningResourceDto> UpdateResourceAsync(
        Guid resourceId,
        UpsertResourceRequest request,
        CancellationToken ct = default)
    {
        var resource = await db.LearningResources.FirstOrDefaultAsync(r => r.Id == resourceId, ct)
            ?? throw new NotFoundException("Không tìm thấy tài liệu đính kèm.", "RESOURCE_NOT_FOUND");

        var (lessonTitle, title, resourceType, url, fileSizeBytes) = await ValidateResourceRequestAsync(request, ct);

        resource.LessonId = request.LessonId;
        resource.Title = title;
        resource.ResourceType = resourceType;
        resource.Url = url;
        resource.FileSizeBytes = fileSizeBytes;

        await db.SaveChangesAsync(ct);

        return new AdminLearningResourceDto(
            resource.Id,
            resource.LessonId,
            lessonTitle,
            resource.Title,
            resource.ResourceType,
            resource.Url,
            resource.FileSizeBytes,
            resource.CreatedAt);
    }

    public async Task DeleteResourceAsync(Guid resourceId, CancellationToken ct = default)
    {
        var resource = await db.LearningResources.FirstOrDefaultAsync(r => r.Id == resourceId, ct)
            ?? throw new NotFoundException("Không tìm thấy tài liệu đính kèm.", "RESOURCE_NOT_FOUND");

        db.LearningResources.Remove(resource);
        await db.SaveChangesAsync(ct);
    }

    // 2.14. Tải ảnh thumbnail lên Object Storage (MinIO)
    public async Task<UploadThumbnailResponse> UploadThumbnailAsync(
        Stream fileStream,
        string fileName,
        string contentType,
        long fileSize,
        CancellationToken ct = default)
    {
        if (fileSize <= 0 || fileSize > MaxThumbnailSizeBytes)
        {
            throw new AppException("Ảnh thumbnail phải nhỏ hơn hoặc bằng 5MB.", 400, "INVALID_FILE_SIZE");
        }

        var ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (!AllowedThumbnailContentTypes.TryGetValue(ext, out var canonicalContentType))
        {
            throw new AppException("Chỉ hỗ trợ định dạng ảnh .jpg, .jpeg, .png hoặc .webp.", 400, "INVALID_FILE_TYPE");
        }

        // Validate actual file header bytes to reject disguised non-image uploads.
        if (!fileStream.CanSeek)
        {
            throw new AppException("Luồng tệp tải lên không hợp lệ.", 400, "INVALID_FILE_TYPE");
        }

        var headerBuf = new byte[12];
        var readLen = await fileStream.ReadAsync(headerBuf, 0, headerBuf.Length, ct);
        fileStream.Position = 0;

        if (!IsValidImageSignature(headerBuf, readLen, ext))
        {
            throw new AppException("Nội dung tệp không khớp định dạng ảnh hợp lệ.", 400, "INVALID_FILE_TYPE");
        }

        var objectName = $"thumbnails/{Guid.NewGuid():N}-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}{ext}";
        var url = await storageService.UploadFileAsync(fileStream, objectName, canonicalContentType, fileSize, ct);
        return new UploadThumbnailResponse(url);
    }

    private async Task<(string CategoryName, string Code, string Title, string Slug, string? Description, string? ThumbnailUrl, string Level)>
        ValidateCourseRequestAsync(Guid? excludeCourseId, UpsertCourseRequest request, CancellationToken ct)
    {
        var category = await db.Categories
            .AsNoTracking()
            .Where(c => c.Id == request.CategoryId)
            .Select(c => new { c.Id, c.Name })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy danh mục.", "CATEGORY_NOT_FOUND");

        var code = LearningInputValidator.ValidateCourseCode(request.Code);
        var title = LearningInputValidator.ValidateRequiredText(request.Title, "Tiêu đề khóa học");
        var slug = LearningInputValidator.ValidateSlug(request.Slug);
        var description = LearningInputValidator.ValidateOptionalDescription(request.Description);
        var thumbnailUrl = LearningInputValidator.ValidateOptionalHttpUrl(request.ThumbnailUrl, "Ảnh đại diện khóa học");
        var level = LearningInputValidator.ValidateCourseLevel(request.Level);

        var duplicateCode = await db.Courses
            .AsNoTracking()
            .AnyAsync(c => c.Code == code && (!excludeCourseId.HasValue || c.Id != excludeCourseId.Value), ct);
        if (duplicateCode)
        {
            throw new ConflictException($"Mã khóa học '{code}' đã tồn tại.", "DUPLICATE_COURSE_CODE");
        }

        var duplicateSlug = await db.Courses
            .AsNoTracking()
            .AnyAsync(c => c.Slug == slug && (!excludeCourseId.HasValue || c.Id != excludeCourseId.Value), ct);
        if (duplicateSlug)
        {
            throw new ConflictException($"Slug '{slug}' đã tồn tại.", "DUPLICATE_SLUG");
        }

        return (category.Name, code, title, slug, description, thumbnailUrl, level);
    }

    private async Task ShiftChaptersFromOrderAsync(
        Guid courseId,
        int fromOrderIndex,
        Guid? excludeChapterId,
        CancellationToken ct)
    {
        var chaptersToShift = await db.Chapters
            .Where(ch =>
                ch.CourseId == courseId &&
                ch.OrderIndex >= fromOrderIndex &&
                (!excludeChapterId.HasValue || ch.Id != excludeChapterId.Value))
            .OrderByDescending(ch => ch.OrderIndex)
            .ToListAsync(ct);

        if (chaptersToShift.Count == 0)
        {
            return;
        }

        foreach (var item in chaptersToShift)
        {
            item.OrderIndex += TempOrderOffset;
        }
        await db.SaveChangesAsync(ct);

        foreach (var item in chaptersToShift)
        {
            item.OrderIndex = item.OrderIndex - TempOrderOffset + 1;
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task ShiftLessonsFromOrderAsync(
        Guid chapterId,
        int fromOrderIndex,
        Guid? excludeLessonId,
        CancellationToken ct)
    {
        var lessonsToShift = await db.Lessons
            .Where(l =>
                l.ChapterId == chapterId &&
                l.OrderIndex >= fromOrderIndex &&
                (!excludeLessonId.HasValue || l.Id != excludeLessonId.Value))
            .OrderByDescending(l => l.OrderIndex)
            .ToListAsync(ct);

        if (lessonsToShift.Count == 0)
        {
            return;
        }

        foreach (var item in lessonsToShift)
        {
            item.OrderIndex += TempOrderOffset;
        }
        await db.SaveChangesAsync(ct);

        foreach (var item in lessonsToShift)
        {
            item.OrderIndex = item.OrderIndex - TempOrderOffset + 1;
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task<(string CourseTitle, string Title, string? Description, int OrderIndex)>
        ValidateChapterRequestAsync(UpsertChapterRequest request, CancellationToken ct)
    {
        var course = await db.Courses
            .AsNoTracking()
            .Where(c => c.Id == request.CourseId && c.DeletedAt == null)
            .Select(c => new { c.Id, c.Title })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy khóa học.", "COURSE_NOT_FOUND");

        var title = LearningInputValidator.ValidateRequiredText(request.Title, "Tên chương học");
        var description = LearningInputValidator.ValidateOptionalDescription(request.Description);
        var orderIndex = LearningInputValidator.ValidatePositiveOrder(request.OrderIndex, "Thứ tự chương");

        return (course.Title, title, description, orderIndex);
    }

    private async Task<((Guid CourseId, string CourseTitle, string ChapterTitle) ChapterInfo, string Title, string Slug, string ContentMarkdown, string? VideoUrl, int? DurationMinutes, int OrderIndex)>
        ValidateLessonRequestAsync(Guid? excludeLessonId, UpsertLessonRequest request, CancellationToken ct)
    {
        var chapter = await db.Chapters
            .AsNoTracking()
            .Where(ch => ch.Id == request.ChapterId && ch.Course.DeletedAt == null)
            .Select(ch => new { ch.Id, ch.Title, ch.CourseId, CourseTitle = ch.Course.Title })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy chương học.", "CHAPTER_NOT_FOUND");

        var title = LearningInputValidator.ValidateRequiredText(request.Title, "Tiêu đề bài học");
        var slug = LearningInputValidator.ValidateSlug(request.Slug);
        if (string.IsNullOrWhiteSpace(request.ContentMarkdown))
        {
            throw new AppException("Nội dung Markdown bài học không được để trống.", 400, "VALIDATION_ERROR");
        }

        var contentMarkdown = request.ContentMarkdown.Trim();
        var videoUrl = LearningInputValidator.ValidateOptionalHttpUrl(request.VideoUrl, "Đường dẫn video");
        var durationMinutes = LearningInputValidator.ValidateOptionalDuration(request.DurationMinutes);
        var orderIndex = LearningInputValidator.ValidatePositiveOrder(request.OrderIndex, "Thứ tự bài học");

        var duplicateSlug = await db.Lessons
            .AsNoTracking()
            .AnyAsync(l =>
                l.Chapter.CourseId == chapter.CourseId &&
                l.Slug == slug &&
                (!excludeLessonId.HasValue || l.Id != excludeLessonId.Value), ct);

        if (duplicateSlug)
        {
            throw new ConflictException($"Slug bài học '{slug}' đã tồn tại trong khóa học này.", "DUPLICATE_SLUG");
        }

        return ((chapter.CourseId, chapter.CourseTitle, chapter.Title), title, slug, contentMarkdown, videoUrl, durationMinutes, orderIndex);
    }

    private async Task<(string LessonType, Guid? ProblemId)> ValidateLessonTypeAndProblemAsync(
        UpsertLessonRequest request,
        CancellationToken ct)
    {
        var normalizedType = string.Equals(request.LessonType?.Trim(), "Practice", StringComparison.OrdinalIgnoreCase)
            ? "Practice"
            : "Theory";

        if (normalizedType == "Practice")
        {
            if (!request.ProblemId.HasValue || !await db.ProblemExistsAsync(request.ProblemId.Value, ct))
            {
                throw new NotFoundException("Vui lòng chọn bài tập lập trình hợp lệ cho mục thực hành.", "PROBLEM_NOT_FOUND");
            }
            return ("Practice", request.ProblemId.Value);
        }

        return ("Theory", null);
    }

    private async Task<(string LessonTitle, string Title, string ResourceType, string Url, long? FileSizeBytes)>
        ValidateResourceRequestAsync(UpsertResourceRequest request, CancellationToken ct)
    {
        var lessonTitle = await db.Lessons
            .AsNoTracking()
            .Where(l => l.Id == request.LessonId && l.Chapter.Course.DeletedAt == null)
            .Select(l => l.Title)
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy bài học.", "LESSON_NOT_FOUND");

        var title = LearningInputValidator.ValidateRequiredText(request.Title, "Tiêu đề tài liệu");
        var resourceType = LearningInputValidator.ValidateResourceType(request.ResourceType);
        var url = LearningInputValidator.ValidateRequiredHttpUrl(request.Url, "Đường dẫn tài liệu");
        var fileSizeBytes = LearningInputValidator.ValidateOptionalFileSize(request.FileSizeBytes);

        return (lessonTitle, title, resourceType, url, fileSizeBytes);
    }

    private async Task SaveWithUniqueConflictHandlingAsync(string message, string errorCode, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException(message, errorCode);
        }
    }

    private async Task<float[]> RequestEmbeddingVectorAsync(string baseUrl, string apiKey, string content, CancellationToken ct)
    {
        var separator = baseUrl.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        var endpoint = $"{baseUrl}{separator}key={Uri.EscapeDataString(apiKey)}";

        using var response = await httpClient.PostAsJsonAsync(
            endpoint,
            new
            {
                content = new { parts = new[] { new { text = content } } },
                outputDimensionality = EmbeddingDimensions
            },
            ct);

        if (!response.IsSuccessStatusCode)
        {
            throw new AppException(
                "Nhà cung cấp Embedding trả về lỗi khi vector hóa bài học.",
                503,
                "EMBEDDING_PROVIDER_ERROR");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

        if (!doc.RootElement.TryGetProperty("embedding", out var embEl) ||
            !embEl.TryGetProperty("values", out var valuesEl) ||
            valuesEl.ValueKind != JsonValueKind.Array)
        {
            throw new AppException(
                "Phản hồi từ dịch vụ Embedding không đúng định dạng.",
                503,
                "EMBEDDING_PROVIDER_ERROR");
        }

        var values = valuesEl.EnumerateArray().Select(e => e.GetSingle()).ToArray();
        if (values.Length != EmbeddingDimensions)
        {
            throw new AppException(
                $"Kích thước vector trả về ({values.Length}) không khớp chuẩn hệ thống ({EmbeddingDimensions}).",
                503,
                "EMBEDDING_DIMENSION_MISMATCH");
        }

        return values;
    }

    private static List<string> SplitMarkdownIntoChunks(string markdown, int maxChars)
    {
        var paragraphs = markdown
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var chunks = new List<string>();
        var current = string.Empty;

        foreach (var paragraph in paragraphs)
        {
            if (paragraph.Length > maxChars)
            {
                if (!string.IsNullOrEmpty(current))
                {
                    chunks.Add(current);
                    current = string.Empty;
                }

                for (var offset = 0; offset < paragraph.Length; offset += maxChars)
                {
                    chunks.Add(paragraph.Substring(offset, Math.Min(maxChars, paragraph.Length - offset)));
                }
                continue;
            }

            if (string.IsNullOrEmpty(current))
            {
                current = paragraph;
            }
            else if (current.Length + 2 + paragraph.Length <= maxChars)
            {
                current = $"{current}\n\n{paragraph}";
            }
            else
            {
                chunks.Add(current);
                current = paragraph;
            }
        }

        if (!string.IsNullOrEmpty(current))
        {
            chunks.Add(current);
        }

        return chunks;
    }

    private static bool IsValidImageSignature(byte[] header, int length, string ext)
    {
        return ext switch
        {
            ".jpg" or ".jpeg" => length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => length >= 8 &&
                      header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                      header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,
            ".webp" => length >= 12 &&
                       header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
                       header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50,
            _ => false
        };
    }

    public async Task<IReadOnlyList<AdminCourseReviewDto>> GetCourseReviewsAsync(
        AdminCourseReviewFilterQuery query,
        CancellationToken ct = default)
    {
        var reviewsQuery = db.CourseReviews
            .AsNoTracking()
            .AsQueryable();

        if (query.CourseId.HasValue)
        {
            reviewsQuery = reviewsQuery.Where(r => r.CourseId == query.CourseId.Value);
        }

        if (query.Rating is >= 1 and <= 5)
        {
            reviewsQuery = reviewsQuery.Where(r => r.Rating == query.Rating.Value);
        }

        if (string.Equals(query.ReplyStatus, "replied", StringComparison.OrdinalIgnoreCase))
        {
            reviewsQuery = reviewsQuery.Where(r => r.AdminReply != null && r.AdminReply != "");
        }
        else if (string.Equals(query.ReplyStatus, "unreplied", StringComparison.OrdinalIgnoreCase))
        {
            reviewsQuery = reviewsQuery.Where(r => r.AdminReply == null || r.AdminReply == "");
        }

        var rows = await reviewsQuery
            .OrderByDescending(r => r.UpdatedAt)
            .Select(r => new
            {
                r.Id,
                r.CourseId,
                CourseTitle = r.Course.Title,
                r.UserId,
                r.Rating,
                r.Comment,
                r.AdminReply,
                r.AdminRepliedAt,
                r.CreatedAt,
                r.UpdatedAt
            })
            .ToListAsync(ct);

        var userIds = rows.Select(r => r.UserId).Distinct().ToList();
        var userMap = await db.GetEnrolledLearnerSummariesAsync(userIds, ct);

        var result = rows.Select(r =>
        {
            var user = userMap.GetValueOrDefault(r.UserId);
            return new AdminCourseReviewDto(
                r.Id,
                r.CourseId,
                r.CourseTitle,
                r.UserId,
                user?.FullName ?? "Học viên",
                user?.Email ?? string.Empty,
                user?.AvatarUrl,
                r.Rating,
                r.Comment,
                r.AdminReply,
                r.AdminRepliedAt,
                r.CreatedAt,
                r.UpdatedAt);
        });

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            result = result.Where(r =>
                r.CourseTitle.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                r.UserFullName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                r.UserEmail.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (r.Comment?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        return result.ToList();
    }

    public async Task<AdminCourseReviewDto> ReplyCourseReviewAsync(
        Guid adminUserId,
        Guid reviewId,
        AdminReplyReviewRequest request,
        CancellationToken ct = default)
    {
        var review = await db.CourseReviews
            .Include(r => r.Course)
            .FirstOrDefaultAsync(r => r.Id == reviewId, ct)
            ?? throw new NotFoundException("Không tìm thấy đánh giá khóa học.", "REVIEW_NOT_FOUND");

        var trimmed = string.IsNullOrWhiteSpace(request.Reply) ? null : request.Reply.Trim();
        if (trimmed is { Length: > 1000 })
        {
            throw new AppException("Nội dung phản hồi không được vượt quá 1000 ký tự.", 400, "VALIDATION_ERROR");
        }

        review.AdminReply = trimmed;
        review.AdminRepliedAt = trimmed is null ? null : DateTimeOffset.UtcNow;
        review.AdminRepliedBy = trimmed is null ? null : adminUserId;

        await db.SaveChangesAsync(ct);

        if (trimmed is not null)
        {
            await notificationDispatcher.DispatchAsync(new NotificationMessage(
                review.UserId,
                NotificationCategories.Learning,
                $"Phản hồi đánh giá khóa học: {review.Course.Title}",
                $"Quản trị viên đã phản hồi đánh giá của bạn: \"{TruncatePreview(trimmed, 140)}\"",
                $"/app/courses/{review.CourseId}"), ct);
        }

        var userMap = await db.GetEnrolledLearnerSummariesAsync([review.UserId], ct);
        var user = userMap.GetValueOrDefault(review.UserId);

        return new AdminCourseReviewDto(
            review.Id,
            review.CourseId,
            review.Course.Title,
            review.UserId,
            user?.FullName ?? "Học viên",
            user?.Email ?? string.Empty,
            user?.AvatarUrl,
            review.Rating,
            review.Comment,
            review.AdminReply,
            review.AdminRepliedAt,
            review.CreatedAt,
            review.UpdatedAt);
    }

    public async Task DeleteCourseReviewAsync(Guid reviewId, CancellationToken ct = default)
    {
        var review = await db.CourseReviews.FirstOrDefaultAsync(r => r.Id == reviewId, ct)
            ?? throw new NotFoundException("Không tìm thấy đánh giá khóa học.", "REVIEW_NOT_FOUND");

        db.CourseReviews.Remove(review);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AdminFaqItemDto>> GetFaqsAsync(CancellationToken ct = default)
    {
        return await db.FaqItems
            .AsNoTracking()
            .OrderBy(f => f.DisplayOrder)
            .ThenBy(f => f.CreatedAt)
            .Select(f => new AdminFaqItemDto(
                f.Id,
                f.Question,
                f.Answer,
                f.Category,
                f.DisplayOrder,
                f.IsPublished,
                f.CreatedAt,
                f.UpdatedAt))
            .ToListAsync(ct);
    }

    public async Task<AdminFaqItemDto> CreateFaqAsync(UpsertFaqRequest request, CancellationToken ct = default)
    {
        var (question, answer, category) = ValidateFaqRequest(request);
        var now = DateTimeOffset.UtcNow;
        var entity = new FaqItem
        {
            Id = Guid.NewGuid(),
            Question = question,
            Answer = answer,
            Category = category,
            DisplayOrder = Math.Max(0, request.DisplayOrder),
            IsPublished = request.IsPublished,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.FaqItems.Add(entity);
        await db.SaveChangesAsync(ct);

        return new AdminFaqItemDto(
            entity.Id,
            entity.Question,
            entity.Answer,
            entity.Category,
            entity.DisplayOrder,
            entity.IsPublished,
            entity.CreatedAt,
            entity.UpdatedAt);
    }

    public async Task<AdminFaqItemDto> UpdateFaqAsync(Guid faqId, UpsertFaqRequest request, CancellationToken ct = default)
    {
        var entity = await db.FaqItems.FirstOrDefaultAsync(f => f.Id == faqId, ct)
            ?? throw new NotFoundException("Không tìm thấy câu hỏi FAQ.", "FAQ_NOT_FOUND");

        var (question, answer, category) = ValidateFaqRequest(request);
        entity.Question = question;
        entity.Answer = answer;
        entity.Category = category;
        entity.DisplayOrder = Math.Max(0, request.DisplayOrder);
        entity.IsPublished = request.IsPublished;
        entity.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);

        return new AdminFaqItemDto(
            entity.Id,
            entity.Question,
            entity.Answer,
            entity.Category,
            entity.DisplayOrder,
            entity.IsPublished,
            entity.CreatedAt,
            entity.UpdatedAt);
    }

    public async Task DeleteFaqAsync(Guid faqId, CancellationToken ct = default)
    {
        var entity = await db.FaqItems.FirstOrDefaultAsync(f => f.Id == faqId, ct)
            ?? throw new NotFoundException("Không tìm thấy câu hỏi FAQ.", "FAQ_NOT_FOUND");

        db.FaqItems.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private static (string Question, string Answer, string Category) ValidateFaqRequest(UpsertFaqRequest request)
    {
        var question = (request.Question ?? string.Empty).Trim();
        var answer = (request.Answer ?? string.Empty).Trim();
        var category = string.IsNullOrWhiteSpace(request.Category) ? "Chung" : request.Category.Trim();

        if (string.IsNullOrEmpty(question) || question.Length > 300)
        {
            throw new AppException("Câu hỏi không được để trống và tối đa 300 ký tự.", 400, "VALIDATION_ERROR");
        }

        if (string.IsNullOrEmpty(answer) || answer.Length > 4000)
        {
            throw new AppException("Câu trả lời không được để trống và tối đa 4000 ký tự.", 400, "VALIDATION_ERROR");
        }

        if (category.Length > 100)
        {
            throw new AppException("Nhóm FAQ tối đa 100 ký tự.", 400, "VALIDATION_ERROR");
        }

        return (question, answer, category);
    }

    private async Task NotifyEnrolledLearnersNewLessonAsync(
        Guid courseId,
        string courseTitle,
        Guid lessonId,
        string lessonTitle,
        CancellationToken ct)
    {
        var coursePublished = await db.Courses
            .AsNoTracking()
            .AnyAsync(c => c.Id == courseId && c.IsPublished && c.DeletedAt == null, ct);

        if (!coursePublished)
        {
            return;
        }

        var learnerIds = await db.Enrollments
            .AsNoTracking()
            .Where(e => e.CourseId == courseId)
            .Select(e => e.UserId)
            .ToListAsync(ct);

        if (learnerIds.Count == 0)
        {
            return;
        }

        var messages = learnerIds.Select(uid => new NotificationMessage(
            uid,
            NotificationCategories.Learning,
            $"Khóa học {courseTitle} có bài học mới",
            $"Bài học \"{lessonTitle}\" vừa được xuất bản. Vào học ngay để cập nhật kiến thức mới nhất.",
            $"/app/lessons/{lessonId}"));

        await notificationDispatcher.DispatchManyAsync(messages, ct);
    }

    private static string TruncatePreview(string value, int maxLength)
        => value.Length <= maxLength ? value : $"{value[..(maxLength - 3)]}...";
}
