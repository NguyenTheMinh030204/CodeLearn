using System.Security.Cryptography;
using System.Text.Json;
using CodeLearn.Learning.Data;
using CodeLearn.Learning.DTOs;
using CodeLearn.Learning.Entities;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CodeLearn.Learning.Services.Roadmap;

public sealed class RoadmapService(
    ILearningDbContext db,
    IRedisCacheService cache) : IRoadmapService
{
    private const int MinCoursesPerRoadmap = 3;
    private static readonly TimeSpan PublishedRoadmapsCacheTtl = TimeSpan.FromSeconds(60);

    public Task<IReadOnlyList<RoadmapDto>> GetPublishedRoadmapsAsync(
        Guid? currentUserId,
        CancellationToken ct = default)
        => LoadRoadmapsAsync(publishedOnly: true, currentUserId, ct);

    public Task<IReadOnlyList<RoadmapDto>> GetAdminRoadmapsAsync(CancellationToken ct = default)
        => LoadRoadmapsAsync(publishedOnly: false, currentUserId: null, ct);

    public async Task<RoadmapDto> CreateRoadmapAsync(
        Guid adminUserId,
        UpsertRoadmapRequest request,
        CancellationToken ct = default)
    {
        var (title, description, orderedCourseIds) = await ValidateRoadmapRequestAsync(request, ct);

        var roadmap = new Entities.Roadmap
        {
            Id = Guid.NewGuid(),
            Code = await GenerateRoadmapCodeAsync(ct),
            Title = title,
            Description = description,
            IsPublished = request.IsPublished,
            CreatedBy = adminUserId
        };

        for (var i = 0; i < orderedCourseIds.Count; i++)
        {
            roadmap.Courses.Add(new RoadmapCourse
            {
                RoadmapId = roadmap.Id,
                CourseId = orderedCourseIds[i],
                OrderIndex = i + 1
            });
        }

        db.Roadmaps.Add(roadmap);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Thử sinh lại mã kèm hậu tố ngẫu nhiên nếu 2 admin tạo lộ trình cùng lúc.
            roadmap.Code = $"RM-{RandomNumberGenerator.GetHexString(6)}";
            await db.SaveChangesAsync(ct);
        }

        await cache.DeleteAsync(RedisCacheKeys.PublishedRoadmaps);
        return await GetSingleRoadmapDtoAsync(roadmap.Id, ct);
    }

    public async Task<RoadmapDto> UpdateRoadmapAsync(
        Guid roadmapId,
        UpsertRoadmapRequest request,
        CancellationToken ct = default)
    {
        var roadmap = await db.Roadmaps
            .FirstOrDefaultAsync(r => r.Id == roadmapId, ct)
            ?? throw new NotFoundException("Không tìm thấy lộ trình học tập.", "ROADMAP_NOT_FOUND");

        var (title, description, orderedCourseIds) = await ValidateRoadmapRequestAsync(request, ct);

        // Thay danh sách khóa học trong transaction để tránh đụng unique index (roadmap_id, order_index).
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        roadmap.Title = title;
        roadmap.Description = description;
        roadmap.IsPublished = request.IsPublished;

        await db.RoadmapCourses
            .Where(rc => rc.RoadmapId == roadmapId)
            .ExecuteDeleteAsync(ct);

        var newLinks = orderedCourseIds.Select((courseId, index) => new RoadmapCourse
        {
            RoadmapId = roadmapId,
            CourseId = courseId,
            OrderIndex = index + 1
        });

        await db.RoadmapCourses.AddRangeAsync(newLinks, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await cache.DeleteAsync(RedisCacheKeys.PublishedRoadmaps);

        return await GetSingleRoadmapDtoAsync(roadmapId, ct);
    }

    public async Task DeleteRoadmapAsync(Guid roadmapId, CancellationToken ct = default)
    {
        var deleted = await db.Roadmaps
            .Where(r => r.Id == roadmapId)
            .ExecuteDeleteAsync(ct);

        if (deleted == 0)
        {
            throw new NotFoundException("Không tìm thấy lộ trình học tập.", "ROADMAP_NOT_FOUND");
        }

        await cache.DeleteAsync(RedisCacheKeys.PublishedRoadmaps);
    }

    private async Task<(string Title, string? Description, List<Guid> OrderedCourseIds)> ValidateRoadmapRequestAsync(
        UpsertRoadmapRequest request,
        CancellationToken ct)
    {
        var title = (request.Title ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(title) || title.Length > 200)
        {
            throw new AppException("Tên lộ trình không được để trống và tối đa 200 ký tự.", 400, "VALIDATION_ERROR");
        }

        var description = string.IsNullOrWhiteSpace(request.Description)
            ? null
            : request.Description.Trim();
        if (description is { Length: > 1000 })
        {
            throw new AppException("Mô tả lộ trình không được vượt quá 1000 ký tự.", 400, "VALIDATION_ERROR");
        }

        var rawCourseIds = request.CourseIds ?? [];
        var orderedUniqueIds = new List<Guid>(rawCourseIds.Count);
        var seen = new HashSet<Guid>();
        foreach (var cid in rawCourseIds)
        {
            if (cid == Guid.Empty) continue;
            if (seen.Add(cid))
            {
                orderedUniqueIds.Add(cid);
            }
        }

        if (orderedUniqueIds.Count < MinCoursesPerRoadmap)
        {
            throw new AppException(
                $"Mỗi lộ trình phải có ít nhất {MinCoursesPerRoadmap} khóa học khác nhau.",
                400,
                "MIN_ROADMAP_COURSES");
        }

        var existingCount = await db.Courses
            .AsNoTracking()
            .CountAsync(c => orderedUniqueIds.Contains(c.Id) && c.DeletedAt == null, ct);

        if (existingCount != orderedUniqueIds.Count)
        {
            throw new NotFoundException("Một hoặc nhiều khóa học trong lộ trình không tồn tại.", "COURSE_NOT_FOUND");
        }

        return (title, description, orderedUniqueIds);
    }

    private async Task<string> GenerateRoadmapCodeAsync(CancellationToken ct)
    {
        var existingCodes = await db.Roadmaps
            .AsNoTracking()
            .Where(r => r.Code.StartsWith("RM-"))
            .Select(r => r.Code)
            .ToListAsync(ct);

        var maxNumber = 0;
        foreach (var code in existingCodes)
        {
            if (code.Length > 3 && int.TryParse(code[3..], out var num) && num > maxNumber)
            {
                maxNumber = num;
            }
        }

        return $"RM-{maxNumber + 1:D3}";
    }

    private async Task<RoadmapDto> GetSingleRoadmapDtoAsync(Guid roadmapId, CancellationToken ct)
    {
        var all = await LoadRoadmapsAsync(publishedOnly: false, currentUserId: null, ct, roadmapId);
        return all.First();
    }

    private sealed record CachedRoadmapCourseRow(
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
        int OrderIndex);

    private sealed record CachedRoadmapRow(
        Guid Id,
        string Code,
        string Title,
        string? Description,
        bool IsPublished,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        List<CachedRoadmapCourseRow> Courses);

    private async Task<IReadOnlyList<RoadmapDto>> LoadRoadmapsAsync(
        bool publishedOnly,
        Guid? currentUserId,
        CancellationToken ct,
        Guid? singleRoadmapId = null)
    {
        List<CachedRoadmapRow>? rows = null;
        var canUsePublishedCache = publishedOnly && !singleRoadmapId.HasValue;

        if (canUsePublishedCache)
        {
            var cachedJson = await cache.GetAsync(RedisCacheKeys.PublishedRoadmaps);
            if (!string.IsNullOrEmpty(cachedJson))
            {
                rows = JsonSerializer.Deserialize<List<CachedRoadmapRow>>(cachedJson);
            }
        }

        if (rows is null)
        {
            var query = db.Roadmaps.AsNoTracking().AsQueryable();

            if (singleRoadmapId.HasValue)
            {
                query = query.Where(r => r.Id == singleRoadmapId.Value);
            }
            else if (publishedOnly)
            {
                query = query.Where(r => r.IsPublished);
            }

            rows = await query
                .OrderByDescending(r => r.CreatedAt)
                .Select(r => new CachedRoadmapRow(
                    r.Id,
                    r.Code,
                    r.Title,
                    r.Description,
                    r.IsPublished,
                    r.CreatedAt,
                    r.UpdatedAt,
                    r.Courses
                        .Where(rc => rc.Course.DeletedAt == null && (!publishedOnly || rc.Course.IsPublished))
                        .OrderBy(rc => rc.OrderIndex)
                        .Select(rc => new CachedRoadmapCourseRow(
                            rc.CourseId,
                            rc.Course.Code,
                            rc.Course.Title,
                            rc.Course.Slug,
                            rc.Course.ThumbnailUrl,
                            rc.Course.Level,
                            rc.Course.Category.Name,
                            rc.Course.Category.Code,
                            rc.Course.Chapters.SelectMany(ch => ch.Lessons).Count(l => l.IsPublished),
                            rc.Course.Chapters
                                .SelectMany(ch => ch.Lessons)
                                .Where(l => l.IsPublished)
                                .Sum(l => l.DurationMinutes ?? 0),
                            rc.Course.IsPublished,
                            rc.OrderIndex))
                        .ToList()))
                .ToListAsync(ct);

            if (canUsePublishedCache)
            {
                await cache.SetAsync(RedisCacheKeys.PublishedRoadmaps, JsonSerializer.Serialize(rows), PublishedRoadmapsCacheTtl);
            }
        }

        var enrolledSet = new HashSet<Guid>();
        var completedByCourse = new Dictionary<Guid, int>();

        if (currentUserId.HasValue && rows.Count > 0)
        {
            var allCourseIds = rows
                .SelectMany(r => r.Courses.Select(c => c.CourseId))
                .Distinct()
                .ToList();

            if (allCourseIds.Count > 0)
            {
                enrolledSet = (await db.Enrollments
                    .AsNoTracking()
                    .Where(e => e.UserId == currentUserId.Value && allCourseIds.Contains(e.CourseId))
                    .Select(e => e.CourseId)
                    .ToListAsync(ct))
                    .ToHashSet();

                completedByCourse = await db.LessonProgresses
                    .AsNoTracking()
                    .Where(lp =>
                        lp.UserId == currentUserId.Value &&
                        lp.IsCompleted &&
                        lp.Lesson.IsPublished &&
                        allCourseIds.Contains(lp.Lesson.Chapter.CourseId))
                    .GroupBy(lp => lp.Lesson.Chapter.CourseId)
                    .Select(g => new { CourseId = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.CourseId, x => x.Count, ct);
            }
        }

        return rows.Select(r =>
        {
            var courseDtos = r.Courses.Select((c, idx) =>
            {
                var isEnrolled = enrolledSet.Contains(c.CourseId);
                var completedLessons = completedByCourse.GetValueOrDefault(c.CourseId, 0);
                var courseProgress = c.LessonCount > 0
                    ? Math.Min(100, (int)Math.Round(completedLessons * 100.0 / c.LessonCount))
                    : 0;

                return new RoadmapCourseItemDto(
                    c.CourseId,
                    c.CourseCode,
                    c.CourseTitle,
                    c.CourseSlug,
                    c.ThumbnailUrl,
                    c.Level,
                    c.CategoryName,
                    c.CategoryCode,
                    c.LessonCount,
                    c.TotalDurationMinutes,
                    c.IsPublished,
                    idx + 1,
                    isEnrolled,
                    completedLessons,
                    courseProgress);
            }).ToList();

            var totalLessons = courseDtos.Sum(c => c.LessonCount);
            var totalCompletedLessons = courseDtos.Sum(c => Math.Min(c.CompletedLessonsCount, c.LessonCount));
            var totalDuration = courseDtos.Sum(c => c.TotalDurationMinutes);
            var completedCourses = courseDtos.Count(c => c.LessonCount > 0 && c.CompletedLessonsCount >= c.LessonCount);
            var roadmapProgress = totalLessons > 0
                ? Math.Min(100, (int)Math.Round(totalCompletedLessons * 100.0 / totalLessons))
                : 0;

            return new RoadmapDto(
                r.Id,
                r.Code,
                r.Title,
                r.Description,
                r.IsPublished,
                courseDtos.Count,
                totalLessons,
                totalDuration,
                completedCourses,
                roadmapProgress,
                r.CreatedAt,
                r.UpdatedAt,
                courseDtos);
        }).ToList();
    }
}
