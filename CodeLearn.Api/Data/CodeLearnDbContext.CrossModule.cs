using CodeLearn.AI.Data;
using CodeLearn.AI.DTOs;
using CodeLearn.AI.Entities;
using CodeLearn.Analytics.Entities;
using CodeLearn.CommunityChat.Data;
using CodeLearn.Judge.Data;
using CodeLearn.Judge.DTOs.Admin;
using CodeLearn.Learning.DTOs.Client;
using CodeLearn.Learning.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Pgvector;
using Pgvector.EntityFrameworkCore;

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

    public Task<bool> IsProblemValidForLessonAsync(Guid problemId, CancellationToken ct = default)
        => Problems.AsNoTracking().AnyAsync(p => p.Id == problemId && p.Scope == "Lesson", ct);

    public async Task AttachProblemToLessonAsync(Guid problemId, Guid lessonId, CancellationToken ct = default)
    {
        var problem = await Problems.FirstOrDefaultAsync(p => p.Id == problemId && p.Scope == "Lesson", ct);
        if (problem is not null && problem.LessonId != lessonId)
        {
            problem.LessonId = lessonId;
            await base.SaveChangesAsync(ct);
        }
    }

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

    public Task<bool> IsProblemAttachedToLessonAsync(Guid problemId, CancellationToken ct = default)
        => Lessons.AsNoTracking().AnyAsync(l => l.ProblemId == problemId, ct);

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
            .Where(sp => sp.UserId == userId && sp.Problem.Scope == "Practice")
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

    private async Task<bool> IsLessonUnlockedInCourseAsync(
        Guid userId,
        Guid courseId,
        Guid targetLessonId,
        CancellationToken ct)
    {
        var orderedLessonIds = await Lessons
            .AsNoTracking()
            .Where(l => l.Chapter.CourseId == courseId && l.IsPublished)
            .OrderBy(l => l.Chapter.OrderIndex)
            .ThenBy(l => l.OrderIndex)
            .Select(l => l.Id)
            .ToListAsync(ct);

        var completedIds = (await LessonProgresses
            .AsNoTracking()
            .Where(lp => lp.UserId == userId && lp.IsCompleted && lp.Lesson.Chapter.CourseId == courseId)
            .Select(lp => lp.LessonId)
            .ToListAsync(ct))
            .ToHashSet();

        if (completedIds.Contains(targetLessonId))
        {
            return true;
        }

        // Tuân thủ quy tắc học tuần tự: bài sau chỉ mở khi toàn bộ bài đứng trước đã hoàn thành.
        foreach (var id in orderedLessonIds)
        {
            if (id == targetLessonId)
            {
                return true;
            }

            if (!completedIds.Contains(id))
            {
                return false;
            }
        }

        return false;
    }

    internal async Task<ProblemAccessStatus> EvaluateLessonAccessAsync(
        Guid userId,
        Guid lessonId,
        CancellationToken ct = default)
    {
        var lesson = await Lessons
            .AsNoTracking()
            .Where(l => l.Id == lessonId && l.IsPublished)
            .Select(l => new
            {
                l.Id,
                l.Chapter.CourseId,
                CourseTitle = l.Chapter.Course.Title,
                CoursePublished = l.Chapter.Course.IsPublished,
                CourseDeletedAt = l.Chapter.Course.DeletedAt
            })
            .FirstOrDefaultAsync(ct);

        if (lesson is null || !lesson.CoursePublished || lesson.CourseDeletedAt is not null)
        {
            return new ProblemAccessStatus(false, true, "LESSON_NOT_FOUND", null, null);
        }

        var isAdmin = await Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.Role == "Admin", ct);
        if (isAdmin)
        {
            return new ProblemAccessStatus(true, false, null, null, null);
        }

        var isEnrolled = await Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.UserId == userId && e.CourseId == lesson.CourseId, ct);

        if (!isEnrolled)
        {
            return new ProblemAccessStatus(
                false,
                false,
                "COURSE_ENROLLMENT_REQUIRED",
                $"Thuộc khóa học \"{lesson.CourseTitle}\" (bạn chưa đăng ký).",
                $"/app/courses/{lesson.CourseId}");
        }

        var unlocked = await IsLessonUnlockedInCourseAsync(userId, lesson.CourseId, lesson.Id, ct);
        if (!unlocked)
        {
            return new ProblemAccessStatus(
                false,
                false,
                "LESSON_LOCKED",
                $"Thuộc khóa học \"{lesson.CourseTitle}\" — bạn chưa học tới bài này.",
                $"/app/courses/{lesson.CourseId}");
        }

        return new ProblemAccessStatus(true, false, null, null, null);
    }

    public async Task<ProblemAccessStatus> EvaluateProblemAccessAsync(
        Guid? userId,
        Guid problemId,
        CancellationToken ct = default)
    {
        var problem = await Problems
            .AsNoTracking()
            .Where(p => p.Id == problemId && p.IsPublished)
            .Select(p => new { p.Id, p.Scope, p.LessonId })
            .FirstOrDefaultAsync(ct);

        if (problem is null)
        {
            return new ProblemAccessStatus(false, true, "PROBLEM_NOT_FOUND", null, null);
        }

        var isAdmin = userId.HasValue &&
            await Users.AsNoTracking().AnyAsync(u => u.Id == userId.Value && u.Role == "Admin", ct);
        if (isAdmin)
        {
            return new ProblemAccessStatus(true, false, null, null, null);
        }

        if (string.Equals(problem.Scope, "Practice", StringComparison.OrdinalIgnoreCase))
        {
            return new ProblemAccessStatus(true, false, null, null, null);
        }

        if (string.Equals(problem.Scope, "Lesson", StringComparison.OrdinalIgnoreCase))
        {
            var linkedLessons = await Lessons
                .AsNoTracking()
                .Where(l =>
                    l.IsPublished &&
                    l.Chapter.Course.IsPublished &&
                    l.Chapter.Course.DeletedAt == null &&
                    ((problem.LessonId.HasValue && l.Id == problem.LessonId.Value) || l.ProblemId == problem.Id))
                .Select(l => new
                {
                    l.Id,
                    l.Chapter.CourseId,
                    CourseTitle = l.Chapter.Course.Title
                })
                .ToListAsync(ct);

            if (linkedLessons.Count == 0)
            {
                return new ProblemAccessStatus(false, true, "PROBLEM_NOT_FOUND", null, null);
            }

            if (!userId.HasValue)
            {
                var first = linkedLessons[0];
                return new ProblemAccessStatus(
                    false,
                    false,
                    "COURSE_ENROLLMENT_REQUIRED",
                    $"Thuộc khóa học \"{first.CourseTitle}\" (bạn chưa đăng ký).",
                    $"/app/courses/{first.CourseId}");
            }

            var courseIds = linkedLessons.Select(x => x.CourseId).Distinct().ToList();
            var enrolledCourseIds = (await Enrollments
                .AsNoTracking()
                .Where(e => e.UserId == userId.Value && courseIds.Contains(e.CourseId))
                .Select(e => e.CourseId)
                .ToListAsync(ct))
                .ToHashSet();

            var enrolledLessons = linkedLessons.Where(l => enrolledCourseIds.Contains(l.CourseId)).ToList();
            if (enrolledLessons.Count == 0)
            {
                var first = linkedLessons[0];
                return new ProblemAccessStatus(
                    false,
                    false,
                    "COURSE_ENROLLMENT_REQUIRED",
                    $"Thuộc khóa học \"{first.CourseTitle}\" (bạn chưa đăng ký).",
                    $"/app/courses/{first.CourseId}");
            }

            foreach (var lesson in enrolledLessons)
            {
                if (await IsLessonUnlockedInCourseAsync(userId.Value, lesson.CourseId, lesson.Id, ct))
                {
                    return new ProblemAccessStatus(true, false, null, null, null);
                }
            }

            var lockedCourse = enrolledLessons[0];
            return new ProblemAccessStatus(
                false,
                false,
                "LESSON_LOCKED",
                $"Thuộc khóa học \"{lockedCourse.CourseTitle}\" — bạn chưa học tới bài này.",
                $"/app/courses/{lockedCourse.CourseId}");
        }

        if (string.Equals(problem.Scope, "Contest", StringComparison.OrdinalIgnoreCase))
        {
            var now = DateTimeOffset.UtcNow;
            var linkedContests = await ContestProblems
                .AsNoTracking()
                .Where(cp => cp.ProblemId == problem.Id && cp.Contest.IsPublished)
                .OrderBy(cp => cp.Contest.StartAt)
                .Select(cp => new { cp.Contest.Id, cp.Contest.Title, cp.Contest.StartAt })
                .ToListAsync(ct);

            if (linkedContests.Count == 0)
            {
                return new ProblemAccessStatus(false, true, "PROBLEM_NOT_FOUND", null, null);
            }

            var startedContests = linkedContests.Where(c => c.StartAt <= now).ToList();
            if (startedContests.Count == 0)
            {
                var upcoming = linkedContests[0];
                return new ProblemAccessStatus(
                    false,
                    false,
                    "CONTEST_NOT_STARTED",
                    $"Bài tập thuộc kỳ thi \"{upcoming.Title}\" (chưa bắt đầu).",
                    $"/app/contests/{upcoming.Id}");
            }

            if (!userId.HasValue)
            {
                var firstStarted = startedContests[0];
                return new ProblemAccessStatus(
                    false,
                    false,
                    "CONTEST_REGISTRATION_REQUIRED",
                    $"Bài tập thuộc kỳ thi \"{firstStarted.Title}\" (bạn chưa đăng ký tham gia).",
                    $"/app/contests/{firstStarted.Id}");
            }

            var startedIds = startedContests.Select(c => c.Id).ToList();
            var isParticipant = await ContestParticipants
                .AsNoTracking()
                .AnyAsync(cp => cp.UserId == userId.Value && startedIds.Contains(cp.ContestId), ct);

            if (isParticipant)
            {
                return new ProblemAccessStatus(true, false, null, null, null);
            }

            var contest = startedContests[0];
            return new ProblemAccessStatus(
                false,
                false,
                "CONTEST_REGISTRATION_REQUIRED",
                $"Bài tập thuộc kỳ thi \"{contest.Title}\" (bạn chưa đăng ký tham gia).",
                $"/app/contests/{contest.Id}");
        }

        return new ProblemAccessStatus(false, true, "PROBLEM_NOT_FOUND", null, null);
    }

    public async Task<IReadOnlyDictionary<Guid, ChatUserSummary>> GetChatUserSummariesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken ct = default)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, ChatUserSummary>();
        }

        return await Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new ChatUserSummary(u.Id, u.FullName, u.AvatarUrl, u.Role))
            .ToDictionaryAsync(u => u.UserId, ct);
    }

    public async Task<AiCourseContext?> GetAiCourseContextAsync(
        Guid courseId,
        Guid userId,
        CancellationToken ct = default)
    {
        var course = await Courses
            .AsNoTracking()
            .Where(c => c.Id == courseId && c.DeletedAt == null && c.IsPublished)
            .Select(c => new AiCourseContext(c.Id, c.Title, c.Level, c.Description))
            .FirstOrDefaultAsync(ct);

        if (course is null)
        {
            return null;
        }

        var enrolled = await Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.CourseId == courseId && e.UserId == userId, ct);

        return enrolled ? course : null;
    }

    public async Task<AiLessonContext?> GetAiLessonContextAsync(
        Guid lessonId,
        Guid userId,
        CancellationToken ct = default)
    {
        var lesson = await Lessons
            .AsNoTracking()
            .Where(l => l.Id == lessonId && l.IsPublished && l.Chapter.Course.IsPublished && l.Chapter.Course.DeletedAt == null)
            .Select(l => new
            {
                l.Id,
                l.Chapter.CourseId,
                CourseTitle = l.Chapter.Course.Title,
                l.Title,
                l.ContentMarkdown,
                l.ProblemId
            })
            .FirstOrDefaultAsync(ct);

        if (lesson is null)
        {
            return null;
        }

        var enrolled = await Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.CourseId == lesson.CourseId && e.UserId == userId, ct);

        if (!enrolled)
        {
            return null;
        }

        var isCompleted = await LessonProgresses
            .AsNoTracking()
            .AnyAsync(lp => lp.UserId == userId && lp.LessonId == lessonId && lp.IsCompleted, ct);

        string? relatedProblemTitle = null;
        Guid? relatedProblemId = null;
        if (lesson.ProblemId is Guid pid)
        {
            var rel = await Problems
                .AsNoTracking()
                .Where(p => p.Id == pid && p.IsPublished && p.Scope != "Contest")
                .Select(p => new { p.Id, p.Title })
                .FirstOrDefaultAsync(ct);
            if (rel is not null)
            {
                relatedProblemId = rel.Id;
                relatedProblemTitle = rel.Title;
            }
        }

        return new AiLessonContext(
            lesson.Id,
            lesson.CourseId,
            lesson.CourseTitle,
            lesson.Title,
            lesson.ContentMarkdown,
            isCompleted,
            relatedProblemId,
            relatedProblemTitle);
    }

    public async Task<AiProblemContext?> GetAiProblemContextAsync(
        Guid problemId,
        CancellationToken ct = default)
    {
        var problem = await Problems
            .AsNoTracking()
            .Where(p => p.Id == problemId && p.IsPublished)
            .Select(p => new
            {
                p.Id,
                p.Code,
                p.Title,
                p.Difficulty,
                p.Scope,
                p.DescriptionMarkdown,
                p.TimeLimitMs,
                p.MemoryLimitKb
            })
            .FirstOrDefaultAsync(ct);

        if (problem is null)
        {
            return null;
        }

        var now = DateTimeOffset.UtcNow;
        var isInActiveContest = await ContestProblems
            .AsNoTracking()
            .AnyAsync(cp => cp.ProblemId == problemId
                && cp.Contest.IsPublished
                && cp.Contest.StartAt <= now
                && cp.Contest.EndAt >= now, ct);

        var samples = await TestCases
            .AsNoTracking()
            .Where(t => t.ProblemId == problemId && t.IsSample)
            .OrderBy(t => t.OrderIndex)
            .Take(3)
            .Select(t => new { t.Input, t.ExpectedOutput })
            .ToListAsync(ct);

        return new AiProblemContext(
            problem.Id,
            problem.Code,
            problem.Title,
            problem.Difficulty,
            problem.Scope,
            isInActiveContest,
            problem.DescriptionMarkdown,
            problem.TimeLimitMs,
            problem.MemoryLimitKb,
            samples.Select(s => (s.Input, s.ExpectedOutput)).ToList());
    }

    public Task<AiSubmissionContext?> GetAiSubmissionContextAsync(
        Guid submissionId,
        Guid userId,
        CancellationToken ct = default)
    {
        return Submissions
            .AsNoTracking()
            .Where(s => s.Id == submissionId && s.UserId == userId)
            .Select(s => new AiSubmissionContext(
                s.Id,
                s.ProblemId,
                s.Status,
                s.CompileOutput,
                s.ErrorMessage,
                s.SourceCode))
            .FirstOrDefaultAsync(ct);
    }

    public Task<string?> GetAiLanguageNameAsync(
        Guid languageId,
        CancellationToken ct = default)
    {
        return ProgrammingLanguages
            .AsNoTracking()
            .Where(l => l.Id == languageId)
            .Select(l => l.Name)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<AiRagChunk>> SearchLessonEmbeddingsAsync(
        float[] queryEmbedding,
        Guid? courseId,
        Guid? lessonId,
        int topK,
        CancellationToken ct = default)
    {
        var vector = new Vector(queryEmbedding);

        var query = from emb in LessonEmbeddings.AsNoTracking()
                    join lesson in Lessons.AsNoTracking() on emb.LessonId equals lesson.Id
                    where lesson.IsPublished
                       && lesson.Chapter.Course.IsPublished
                       && lesson.Chapter.Course.DeletedAt == null
                    select new { emb, lesson.Title, lesson.Chapter.CourseId };

        if (lessonId.HasValue)
        {
            query = query.Where(x => x.emb.LessonId == lessonId.Value);
        }
        else if (courseId.HasValue)
        {
            query = query.Where(x => x.CourseId == courseId.Value);
        }

        return await query
            .OrderBy(x => x.emb.Embedding.CosineDistance(vector))
            .Take(topK)
            .Select(x => new AiRagChunk(
                x.emb.LessonId,
                x.Title,
                x.emb.ChunkIndex,
                x.emb.ChunkContent))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<AiCatalogCourseItem>> GetPublishedCoursesForAiAsync(
        CancellationToken ct = default)
    {
        return await Courses
            .AsNoTracking()
            .Where(c => c.IsPublished && c.DeletedAt == null)
            .OrderBy(c => c.Level)
            .ThenBy(c => c.Title)
            .Take(20)
            .Select(c => new AiCatalogCourseItem(
                c.Id,
                c.Title,
                c.Level,
                c.Category.Name))
            .ToListAsync(ct);
    }

    public async Task<AiLearnerProfile?> GetAiLearnerProfileAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        var fullName = await Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(ct);

        if (string.IsNullOrWhiteSpace(fullName))
        {
            return null;
        }

        var solvedDiffs = await UserSolvedProblems
            .AsNoTracking()
            .Where(s => s.UserId == userId)
            .Select(s => s.Problem.Difficulty)
            .ToListAsync(ct);

        var solvedEasy = solvedDiffs.Count(d => d == "Easy");
        var solvedMedium = solvedDiffs.Count(d => d == "Medium");
        var solvedHard = solvedDiffs.Count(d => d == "Hard");

        var enrollments = await Enrollments
            .AsNoTracking()
            .Where(e => e.UserId == userId && e.Course.IsPublished && e.Course.DeletedAt == null)
            .OrderByDescending(e => e.EnrolledAt)
            .Take(6)
            .Select(e => new { e.CourseId, e.Course.Title })
            .ToListAsync(ct);

        var enrolledCourses = new List<AiEnrolledCourseSummary>(enrollments.Count);
        if (enrollments.Count > 0)
        {
            var courseIds = enrollments.Select(e => e.CourseId).ToList();

            var totalByCourse = await Lessons
                .AsNoTracking()
                .Where(l => l.IsPublished && courseIds.Contains(l.Chapter.CourseId))
                .GroupBy(l => l.Chapter.CourseId)
                .Select(g => new { CourseId = g.Key, Total = g.Count() })
                .ToDictionaryAsync(x => x.CourseId, x => x.Total, ct);

            var completedByCourse = await LessonProgresses
                .AsNoTracking()
                .Where(lp => lp.UserId == userId && lp.IsCompleted && courseIds.Contains(lp.Lesson.Chapter.CourseId))
                .GroupBy(lp => lp.Lesson.Chapter.CourseId)
                .Select(g => new { CourseId = g.Key, Completed = g.Count() })
                .ToDictionaryAsync(x => x.CourseId, x => x.Completed, ct);

            foreach (var e in enrollments)
            {
                enrolledCourses.Add(new AiEnrolledCourseSummary(
                    e.CourseId,
                    e.Title,
                    completedByCourse.GetValueOrDefault(e.CourseId, 0),
                    totalByCourse.GetValueOrDefault(e.CourseId, 0)));
            }
        }

        var recentSubmissions = await Submissions
            .AsNoTracking()
            .Where(s => s.UserId == userId && s.ContestId == null)
            .OrderByDescending(s => s.SubmittedAt)
            .Take(5)
            .Select(s => new AiRecentSubmissionSummary(
                s.Problem.Code,
                s.Problem.Title,
                s.Language.Name,
                s.Status,
                s.SubmittedAt))
            .ToListAsync(ct);

        return new AiLearnerProfile(
            fullName,
            solvedEasy,
            solvedMedium,
            solvedHard,
            enrolledCourses,
            recentSubmissions);
    }

    public async Task<IReadOnlyList<AiRoadmapItem>> GetPublishedRoadmapsForAiAsync(
        CancellationToken ct = default)
    {
        return await Roadmaps
            .AsNoTracking()
            .Where(r => r.IsPublished)
            .OrderBy(r => r.Title)
            .Take(10)
            .Select(r => new AiRoadmapItem(
                r.Id,
                r.Title,
                r.Description,
                r.Courses
                    .Where(rc => rc.Course.IsPublished && rc.Course.DeletedAt == null)
                    .OrderBy(rc => rc.OrderIndex)
                    .Select(rc => new AiRoadmapCourseItem(
                        rc.CourseId,
                        rc.Course.Title,
                        rc.Course.Level))
                    .ToList()))
            .ToListAsync(ct);
    }

    public Task<AiSubmissionContext?> GetLatestSubmissionForProblemAsync(
        Guid problemId,
        Guid userId,
        CancellationToken ct = default)
    {
        return Submissions
            .AsNoTracking()
            .Where(s => s.ProblemId == problemId && s.UserId == userId && s.ContestId == null)
            .OrderByDescending(s => s.SubmittedAt)
            .Select(s => new AiSubmissionContext(
                s.Id,
                s.ProblemId,
                s.Status,
                s.CompileOutput,
                s.ErrorMessage,
                s.SourceCode))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<AiPracticeProblemSuggestion>> GetSuggestedPracticeProblemsAsync(
        Guid userId,
        int limit = 5,
        CancellationToken ct = default)
    {
        var solvedIds = await UserSolvedProblems
            .AsNoTracking()
            .Where(s => s.UserId == userId)
            .Select(s => s.ProblemId)
            .ToListAsync(ct);

        return await (
            from p in Problems.AsNoTracking()
            join c in Categories.AsNoTracking() on p.CategoryId equals c.Id
            where p.IsPublished && p.Scope == "Practice" && !solvedIds.Contains(p.Id)
            orderby p.Difficulty == "Easy" ? 0 : p.Difficulty == "Medium" ? 1 : 2, p.Code
            select new AiPracticeProblemSuggestion(
                p.Id,
                p.Title,
                p.Difficulty,
                c.Name))
            .Take(Math.Clamp(limit, 1, 10))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<AdminAiLessonRagDto>> GetAdminAiLessonRagStatusesAsync(
        CancellationToken ct = default)
    {
        var chunkCounts = await LessonEmbeddings
            .AsNoTracking()
            .GroupBy(e => e.LessonId)
            .Select(g => new { LessonId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.LessonId, x => x.Count, ct);

        var lessons = await Lessons
            .AsNoTracking()
            .Where(l => l.Chapter.Course.DeletedAt == null)
            .OrderBy(l => l.Chapter.Course.Title)
            .ThenBy(l => l.Chapter.OrderIndex)
            .ThenBy(l => l.OrderIndex)
            .Select(l => new
            {
                l.Id,
                l.ChapterId,
                l.Title,
                CourseTitle = l.Chapter.Course.Title,
                l.EmbeddingStatus,
                l.LastEmbeddedAt
            })
            .ToListAsync(ct);

        return lessons
            .Select(l => new AdminAiLessonRagDto(
                l.Id,
                l.ChapterId,
                l.Title,
                l.CourseTitle,
                l.EmbeddingStatus,
                chunkCounts.GetValueOrDefault(l.Id, 0),
                l.LastEmbeddedAt))
            .ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetAiUserNamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken ct = default)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        return await Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
    }
}
