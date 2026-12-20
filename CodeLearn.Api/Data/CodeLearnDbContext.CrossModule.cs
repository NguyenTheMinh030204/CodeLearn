using CodeLearn.AI.Entities;
using CodeLearn.Analytics.Entities;
using CodeLearn.Judge.Data;
using CodeLearn.Judge.DTOs.Admin;
using CodeLearn.Learning.DTOs.Client;
using CodeLearn.Learning.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Pgvector;

namespace CodeLearn.Api.Data;

public sealed partial class CodeLearnDbContext
{
    public async Task<IReadOnlyList<RelatedProblemDto>> GetPublishedRelatedProblemsAsync(
        Guid lessonId,
        CancellationToken ct = default)
    {
        return await Problems
            .AsNoTracking()
            .Where(p => p.LessonId == lessonId && p.IsPublished)
            .OrderBy(p => p.Code)
            .Select(p => new RelatedProblemDto(p.Id, p.Code, p.Title, p.Difficulty))
            .ToListAsync(ct);
    }

    public Task<bool> HasRelatedProblemsAsync(Guid lessonId, CancellationToken ct = default)
        => Problems.AsNoTracking().AnyAsync(p => p.LessonId == lessonId, ct);

    public Task<bool> ProblemExistsAsync(Guid problemId, CancellationToken ct = default)
        => Problems.AsNoTracking().AnyAsync(p => p.Id == problemId, ct);

    public Task<bool> CategoryHasProblemsAsync(Guid categoryId, CancellationToken ct = default)
        => Problems.AsNoTracking().AnyAsync(p => p.CategoryId == categoryId, ct);

    public async Task<IReadOnlyDictionary<Guid, CodeLearn.Learning.DTOs.Admin.EnrolledLearnerSummary>> GetEnrolledLearnerSummariesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken ct = default)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, CodeLearn.Learning.DTOs.Admin.EnrolledLearnerSummary>();
        }

        var rows = await Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new CodeLearn.Learning.DTOs.Admin.EnrolledLearnerSummary(
                u.Id,
                u.FullName,
                u.Email,
                u.AvatarUrl))
            .ToListAsync(ct);

        return rows.ToDictionary(x => x.UserId);
    }

    public async Task ReplaceLessonEmbeddingsAsync(
        Guid lessonId,
        IReadOnlyList<(int ChunkIndex, string ChunkContent, float[] Embedding)> chunks,
        CancellationToken ct = default)
    {
        // Bọc transaction để nếu ghi vector mới bị lỗi thì vẫn giữ nguyên dữ liệu cũ.
        await using var tx = await Database.BeginTransactionAsync(ct);

        await LessonEmbeddings
            .Where(e => e.LessonId == lessonId)
            .ExecuteDeleteAsync(ct);

        var now = DateTimeOffset.UtcNow;
        var entities = chunks.Select(c => new LessonEmbedding
        {
            LessonId = lessonId,
            ChunkIndex = c.ChunkIndex,
            ChunkContent = c.ChunkContent,
            Embedding = new Vector(c.Embedding),
            CreatedAt = now
        });

        await LessonEmbeddings.AddRangeAsync(entities, ct);
        await Lessons
            .Where(l => l.Id == lessonId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(l => l.EmbeddingStatus, "Synced")
                      .SetProperty(l => l.LastEmbeddedAt, now),
                ct);
        await base.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public Task<bool> CategoryExistsAsync(Guid categoryId, CancellationToken ct = default)
        => Categories.AsNoTracking().AnyAsync(c => c.Id == categoryId, ct);

    public Task<string?> GetCategoryNameAsync(Guid categoryId, CancellationToken ct = default)
        => Categories.AsNoTracking().Where(c => c.Id == categoryId).Select(c => c.Name).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, string>> GetCategoryNamesAsync(
        IReadOnlyCollection<Guid> categoryIds,
        CancellationToken ct = default)
    {
        if (categoryIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        return await Categories
            .AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);
    }

    public Task<bool> LessonExistsAsync(Guid lessonId, CancellationToken ct = default)
        => Lessons.AsNoTracking().AnyAsync(l => l.Id == lessonId, ct);

    public async Task<IReadOnlyDictionary<Guid, JudgeUserSummary>> GetUserSummariesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken ct = default)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, JudgeUserSummary>();
        }

        var rows = await Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new JudgeUserSummary(u.Id, u.FullName, u.Email))
            .ToListAsync(ct);

        return rows.ToDictionary(x => x.UserId);
    }

    public async Task<IReadOnlyList<UnlockedBadgeDto>> EvaluateAndUnlockBadgesAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        var earnedBadgeIds = await UserBadges
            .AsNoTracking()
            .Where(ub => ub.UserId == userId)
            .Select(ub => ub.BadgeId)
            .ToListAsync(ct);

        var candidateBadges = await Badges
            .AsNoTracking()
            .Where(b => !earnedBadgeIds.Contains(b.Id))
            .ToListAsync(ct);

        if (candidateBadges.Count == 0)
        {
            return [];
        }

        var solvedAgg = await UserSolvedProblems
            .AsNoTracking()
            .Where(sp => sp.UserId == userId && sp.Problem.LessonId == null)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Points = g.Sum(x => x.PointsAwarded) })
            .FirstOrDefaultAsync(ct);

        var solvedCount = solvedAgg?.Count ?? 0;
        var totalPoints = solvedAgg?.Points ?? 0;

        var lessonsCompleted = await LessonProgresses
            .AsNoTracking()
            .CountAsync(lp => lp.UserId == userId && lp.IsCompleted, ct);

        var coursesCompleted = await Enrollments
            .AsNoTracking()
            .CountAsync(e => e.UserId == userId && e.CompletedAt != null, ct);

        var now = DateTimeOffset.UtcNow;
        var unlocked = new List<UnlockedBadgeDto>();

        foreach (var badge in candidateBadges)
        {
            var currentValue = badge.CriteriaType switch
            {
                "SolvedCount" => solvedCount,
                "TotalPoints" => totalPoints,
                "LessonsCompleted" => lessonsCompleted,
                "CoursesCompleted" => coursesCompleted,
                _ => 0
            };

            if (currentValue >= badge.CriteriaThreshold)
            {
                UserBadges.Add(new UserBadge
                {
                    UserId = userId,
                    BadgeId = badge.Id,
                    EarnedAt = now
                });
                unlocked.Add(new UnlockedBadgeDto(badge.Id, badge.Code, badge.Name));
            }
        }

        if (unlocked.Count > 0)
        {
            try
            {
                await base.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Worker khác đã mở khóa huy hiệu này song song trước đó.
                ChangeTracker.Clear();
                return [];
            }
        }

        return unlocked;
    }

    public async Task<IReadOnlyList<(Guid BadgeId, string Code, string Name)>> EvaluateAndUnlockBadgesForLearningAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        var unlocked = await EvaluateAndUnlockBadgesAsync(userId, ct);
        return unlocked.Select(b => (b.Id, b.Code, b.Name)).ToList();
    }

    public async Task MarkPracticeLessonsCompletedAsync(
        Guid userId,
        Guid problemId,
        DateTimeOffset completedAt,
        CancellationToken ct = default)
    {
        var practiceLessons = await Lessons
            .AsNoTracking()
            .Where(l => l.LessonType == "Practice" && l.ProblemId == problemId && l.IsPublished)
            .Select(l => new { l.Id, l.Chapter.CourseId })
            .ToListAsync(ct);

        if (practiceLessons.Count == 0)
        {
            return;
        }

        var enrolledCourseIds = (await Enrollments
            .AsNoTracking()
            .Where(e => e.UserId == userId)
            .Select(e => e.CourseId)
            .ToListAsync(ct))
            .ToHashSet();

        var targetLessonIds = practiceLessons
            .Where(l => enrolledCourseIds.Contains(l.CourseId))
            .Select(l => l.Id)
            .ToList();

        if (targetLessonIds.Count == 0)
        {
            return;
        }

        var existingProgresses = await LessonProgresses
            .Where(lp => lp.UserId == userId && targetLessonIds.Contains(lp.LessonId))
            .ToDictionaryAsync(lp => lp.LessonId, ct);

        foreach (var lid in targetLessonIds)
        {
            if (existingProgresses.TryGetValue(lid, out var existing))
            {
                if (!existing.IsCompleted)
                {
                    existing.IsCompleted = true;
                    existing.CompletedAt = completedAt;
                    existing.LastAccessedAt = completedAt;
                }
            }
            else
            {
                LessonProgresses.Add(new LessonProgress
                {
                    UserId = userId,
                    LessonId = lid,
                    IsCompleted = true,
                    CompletedAt = completedAt,
                    LastAccessedAt = completedAt
                });
            }
        }

        try
        {
            await base.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Worker khác đã ghi tiến độ cho bài học này trước đó.
            ChangeTracker.Clear();
        }

        // Cập nhật CompletedAt cho các khóa học mà học viên vừa hoàn thành đủ toàn bộ bài đã xuất bản.
        var affectedCourseIds = practiceLessons
            .Where(l => enrolledCourseIds.Contains(l.CourseId))
            .Select(l => l.CourseId)
            .Distinct()
            .ToList();

        foreach (var courseId in affectedCourseIds)
        {
            var enrollment = await Enrollments
                .FirstOrDefaultAsync(e => e.UserId == userId && e.CourseId == courseId && e.CompletedAt == null, ct);
            if (enrollment is null)
            {
                continue;
            }

            var publishedLessonIds = await Lessons
                .AsNoTracking()
                .Where(l => l.Chapter.CourseId == courseId && l.IsPublished)
                .Select(l => l.Id)
                .ToListAsync(ct);

            if (publishedLessonIds.Count == 0)
            {
                continue;
            }

            var completedCount = await LessonProgresses
                .AsNoTracking()
                .CountAsync(lp => lp.UserId == userId && lp.IsCompleted && publishedLessonIds.Contains(lp.LessonId), ct);

            if (completedCount >= publishedLessonIds.Count)
            {
                enrollment.CompletedAt = completedAt;
                await base.SaveChangesAsync(ct);
            }
        }
    }
}
