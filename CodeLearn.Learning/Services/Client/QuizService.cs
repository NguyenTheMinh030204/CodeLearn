using System.Text.Json;
using CodeLearn.Learning.Data;
using CodeLearn.Learning.DTOs.Client;
using CodeLearn.Learning.Entities;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Notifications;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Learning.Services.Client;

public sealed class QuizService(
    ILearningDbContext db,
    INotificationDispatcher notificationDispatcher) : IQuizService
{
    private const int CooldownThresholdFails = 3;
    private const int CooldownSeconds = 60;

    public async Task<QuizStateDto> GetQuizStateAsync(
        Guid userId,
        bool isAdmin,
        Guid lessonId,
        CancellationToken ct = default)
    {
        var lessonInfo = await EnsureQuizAccessibleAsync(userId, isAdmin, lessonId, ct);

        var activeQuestions = await db.QuizQuestions
            .AsNoTracking()
            .Include(q => q.Options)
            .Include(q => q.RelatedLesson)
            .Where(q => q.LessonId == lessonId && q.IsActive)
            .OrderBy(q => q.OrderIndex)
            .ToListAsync(ct);

        var totalPool = activeQuestions.Count;
        var perAttempt = lessonInfo.QuizQuestionCount.HasValue && lessonInfo.QuizQuestionCount.Value > 0
            ? Math.Min(lessonInfo.QuizQuestionCount.Value, totalPool)
            : totalPool;

        var isCompleted = await db.LessonProgresses
            .AsNoTracking()
            .AnyAsync(lp => lp.UserId == userId && lp.LessonId == lessonId && lp.IsCompleted, ct);

        var attempts = await db.QuizAttempts
            .Where(a => a.UserId == userId && a.LessonId == lessonId)
            .OrderByDescending(a => a.StartedAt)
            .ToListAsync(ct);

        var submittedAttempts = attempts.Where(a => a.Status == "Submitted").ToList();
        var bestScore = submittedAttempts.Count > 0 ? submittedAttempts.Max(a => a.ScorePercent) : 0;
        var consecutiveFails = CountConsecutiveFails(submittedAttempts);
        var nextAttemptAt = ComputeNextAttemptAt(submittedAttempts, consecutiveFails);
        var now = DateTimeOffset.UtcNow;

        IReadOnlyList<QuizReviewItemDto>? lastPassedReview = null;
        var latestPassed = submittedAttempts.FirstOrDefault(a => a.IsPassed);
        if (latestPassed is not null)
        {
            lastPassedReview = BuildReviewItemsFromAttempt(latestPassed, activeQuestions);
        }

        var inProgressAttempt = attempts.FirstOrDefault(a => a.Status == "InProgress");
        IReadOnlyList<QuizQuestionClientDto> clientQuestions = [];
        Guid? activeAttemptId = null;

        if (totalPool > 0 && (nextAttemptAt is null || now >= nextAttemptAt.Value))
        {
            if (inProgressAttempt is null && !isCompleted)
            {
                var drawnIds = activeQuestions
                    .OrderBy(_ => Random.Shared.Next())
                    .Take(perAttempt)
                    .Select(q => q.Id)
                    .ToList();

                inProgressAttempt = new QuizAttempt
                {
                    UserId = userId,
                    LessonId = lessonId,
                    Status = "InProgress",
                    QuestionIdsJson = JsonSerializer.Serialize(drawnIds),
                    TotalQuestions = drawnIds.Count,
                    StartedAt = now
                };
                db.QuizAttempts.Add(inProgressAttempt);
                await db.SaveChangesAsync(ct);
            }

            if (inProgressAttempt is not null)
            {
                activeAttemptId = inProgressAttempt.Id;
                var drawnIds = DeserializeGuidList(inProgressAttempt.QuestionIdsJson);
                var questionMap = activeQuestions.ToDictionary(q => q.Id);
                clientQuestions = drawnIds
                    .Where(questionMap.ContainsKey)
                    .Select(id => questionMap[id])
                    .Select(q => new QuizQuestionClientDto(
                        q.Id,
                        q.ContentMarkdown,
                        q.Options
                            .OrderBy(_ => GetDeterministicShuffleKey(inProgressAttempt.Id, q.Id))
                            .ThenBy(o => o.OrderIndex)
                            .Select(o => new QuizOptionClientDto(o.Id, o.Content))
                            .ToList()))
                    .ToList();
            }
        }

        return new QuizStateDto(
            lessonId,
            lessonInfo.PassScorePercent,
            totalPool,
            perAttempt,
            isCompleted,
            bestScore,
            submittedAttempts.Count,
            consecutiveFails,
            nextAttemptAt,
            activeAttemptId,
            clientQuestions,
            lastPassedReview);
    }

    public async Task<SubmitQuizResultDto> SubmitQuizAsync(
        Guid userId,
        bool isAdmin,
        Guid lessonId,
        SubmitQuizRequest request,
        CancellationToken ct = default)
    {
        var lessonInfo = await EnsureQuizAccessibleAsync(userId, isAdmin, lessonId, ct);

        var attempt = await db.QuizAttempts
            .FirstOrDefaultAsync(a =>
                a.Id == request.AttemptId &&
                a.UserId == userId &&
                a.LessonId == lessonId &&
                a.Status == "InProgress", ct)
            ?? throw new NotFoundException("Không tìm thấy lượt làm bài hợp lệ hoặc lượt thi đã được nộp.", "QUIZ_ATTEMPT_NOT_FOUND");

        var drawnQuestionIds = DeserializeGuidList(attempt.QuestionIdsJson);
        if (drawnQuestionIds.Count == 0)
        {
            throw new AppException("Đề thi hiện tại không có câu hỏi nào.", 400, "QUIZ_EMPTY");
        }

        var questions = await db.QuizQuestions
            .AsNoTracking()
            .Include(q => q.Options)
            .Include(q => q.RelatedLesson)
            .Where(q => drawnQuestionIds.Contains(q.Id))
            .ToListAsync(ct);

        var questionMap = questions.ToDictionary(q => q.Id);
        var answerMap = request.Answers
            .GroupBy(a => a.QuestionId)
            .ToDictionary(g => g.Key, g => g.Last().SelectedOptionId);

        var now = DateTimeOffset.UtcNow;
        var correctCount = 0;
        var totalQuestions = drawnQuestionIds.Count;
        var wrongByLesson = new Dictionary<Guid, (string Title, int Count)>();
        var reviewItems = new List<QuizReviewItemDto>();

        foreach (var qId in drawnQuestionIds)
        {
            if (!questionMap.TryGetValue(qId, out var q))
            {
                continue;
            }

            var correctOption = q.Options.FirstOrDefault(o => o.IsCorrect);
            if (correctOption is null)
            {
                continue;
            }

            answerMap.TryGetValue(qId, out var selectedOptionId);
            var isValidOption = selectedOptionId != Guid.Empty && q.Options.Any(o => o.Id == selectedOptionId);
            var selected = isValidOption ? selectedOptionId : (Guid?)null;
            var isCorrect = selected.HasValue && selected.Value == correctOption.Id;

            if (isCorrect)
            {
                correctCount++;
            }
            else if (q.RelatedLessonId.HasValue && q.RelatedLesson is not null)
            {
                var relId = q.RelatedLessonId.Value;
                if (wrongByLesson.TryGetValue(relId, out var existing))
                {
                    wrongByLesson[relId] = (existing.Title, existing.Count + 1);
                }
                else
                {
                    wrongByLesson[relId] = (q.RelatedLesson.Title, 1);
                }
            }

            reviewItems.Add(new QuizReviewItemDto(
                q.Id,
                q.ContentMarkdown,
                selected,
                correctOption.Id,
                isCorrect,
                q.Explanation,
                q.RelatedLessonId,
                q.RelatedLesson?.Title));
        }

        var scorePercent = totalQuestions == 0
            ? 0
            : (int)Math.Round(correctCount * 100.0 / totalQuestions, MidpointRounding.AwayFromZero);
        var passed = scorePercent >= lessonInfo.PassScorePercent;

        attempt.Status = "Submitted";
        attempt.AnswersJson = JsonSerializer.Serialize(answerMap);
        attempt.CorrectCount = correctCount;
        attempt.TotalQuestions = totalQuestions;
        attempt.ScorePercent = scorePercent;
        attempt.IsPassed = passed;
        attempt.SubmittedAt = now;

        DateTimeOffset? nextAttemptAt = null;
        if (!passed)
        {
            var priorSubmitted = await db.QuizAttempts
                .AsNoTracking()
                .Where(a => a.UserId == userId && a.LessonId == lessonId && a.Status == "Submitted" && a.Id != attempt.Id)
                .OrderByDescending(a => a.StartedAt)
                .ToListAsync(ct);

            var consecutiveFails = 1 + CountConsecutiveFails(priorSubmitted);
            if (consecutiveFails >= CooldownThresholdFails)
            {
                nextAttemptAt = now.AddSeconds(CooldownSeconds);
            }
        }
        else
        {
            await MarkQuizLessonCompletedAsync(userId, lessonId, lessonInfo.CourseId, lessonInfo.CourseTitle, now, ct);
        }

        await db.SaveChangesAsync(ct);

        if (passed)
        {
            // Chỉ trả lời giải và đáp án chi tiết sau khi học viên đã đạt ngưỡng điểm.
            return new SubmitQuizResultDto(
                attempt.Id,
                correctCount,
                totalQuestions,
                scorePercent,
                lessonInfo.PassScorePercent,
                true,
                null,
                [],
                reviewItems);
        }

        var reviewHints = wrongByLesson
            .OrderByDescending(x => x.Value.Count)
            .Select(x => new QuizReviewHintDto(x.Key, x.Value.Title, x.Value.Count))
            .ToList();

        return new SubmitQuizResultDto(
            attempt.Id,
            correctCount,
            totalQuestions,
            scorePercent,
            lessonInfo.PassScorePercent,
            false,
            nextAttemptAt,
            reviewHints,
            null);
    }

    private async Task<(Guid CourseId, string CourseTitle, int PassScorePercent, int? QuizQuestionCount)> EnsureQuizAccessibleAsync(
        Guid userId,
        bool isAdmin,
        Guid lessonId,
        CancellationToken ct)
    {
        var lessonInfo = await db.Lessons
            .AsNoTracking()
            .Where(l => l.Id == lessonId && l.Chapter.Course.DeletedAt == null)
            .Select(l => new
            {
                l.Id,
                l.LessonType,
                l.IsPublished,
                l.PassScorePercent,
                l.QuizQuestionCount,
                CourseId = l.Chapter.CourseId,
                CourseTitle = l.Chapter.Course.Title,
                CourseIsPublished = l.Chapter.Course.IsPublished
            })
            .FirstOrDefaultAsync(ct);

        if (lessonInfo is null || (!isAdmin && (!lessonInfo.IsPublished || !lessonInfo.CourseIsPublished)))
        {
            throw new NotFoundException("Không tìm thấy bài kiểm tra.", "LESSON_NOT_FOUND");
        }

        if (!string.Equals(lessonInfo.LessonType, "Quiz", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException("Bài học này không phải là bài kiểm tra Quiz.", 400, "NOT_A_QUIZ_LESSON");
        }

        var isEnrolled = await db.Enrollments
            .AsNoTracking()
            .AnyAsync(e => e.UserId == userId && e.CourseId == lessonInfo.CourseId, ct);

        if (!isEnrolled && !isAdmin)
        {
            throw new ForbiddenException("Bạn cần đăng ký khóa học trước khi làm bài kiểm tra.", "FORBIDDEN_LESSON_ACCESS");
        }

        if (!isAdmin)
        {
            var publishedLessonIds = await db.Lessons
                .AsNoTracking()
                .Where(l => l.Chapter.CourseId == lessonInfo.CourseId && l.IsPublished)
                .OrderBy(l => l.Chapter.OrderIndex)
                .ThenBy(l => l.OrderIndex)
                .Select(l => l.Id)
                .ToListAsync(ct);

            var completedLessonIds = (await db.LessonProgresses
                .AsNoTracking()
                .Where(lp => lp.UserId == userId && lp.IsCompleted && publishedLessonIds.Contains(lp.LessonId))
                .Select(lp => lp.LessonId)
                .ToListAsync(ct))
                .ToHashSet();

            var lockedLessonIds = LearningService.ComputeLockedLessonIds(publishedLessonIds, completedLessonIds, bypassLock: false);
            if (lockedLessonIds.Contains(lessonId))
            {
                throw new ForbiddenException("Bạn cần hoàn thành bài học trước đó để mở khóa bài kiểm tra này.", "LESSON_LOCKED");
            }
        }

        return (lessonInfo.CourseId, lessonInfo.CourseTitle, lessonInfo.PassScorePercent, lessonInfo.QuizQuestionCount);
    }

    private async Task MarkQuizLessonCompletedAsync(
        Guid userId,
        Guid lessonId,
        Guid courseId,
        string courseTitle,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var progress = await db.LessonProgresses
            .FirstOrDefaultAsync(lp => lp.UserId == userId && lp.LessonId == lessonId, ct);

        if (progress is null)
        {
            db.LessonProgresses.Add(new LessonProgress
            {
                UserId = userId,
                LessonId = lessonId,
                IsCompleted = true,
                CompletedAt = now,
                LastAccessedAt = now
            });
        }
        else
        {
            progress.LastAccessedAt = now;
            if (!progress.IsCompleted || progress.CompletedAt is null)
            {
                progress.CompletedAt = now;
            }
            progress.IsCompleted = true;
        }

        var publishedLessonIds = await db.Lessons
            .AsNoTracking()
            .Where(l => l.Chapter.CourseId == courseId && l.IsPublished)
            .Select(l => l.Id)
            .ToListAsync(ct);

        var otherCompletedCount = await db.LessonProgresses
            .AsNoTracking()
            .CountAsync(lp => lp.UserId == userId && lp.IsCompleted && lp.LessonId != lessonId && publishedLessonIds.Contains(lp.LessonId), ct);

        var totalCompleted = otherCompletedCount + (publishedLessonIds.Contains(lessonId) ? 1 : 0);
        var enrollment = await db.Enrollments.FirstOrDefaultAsync(e => e.UserId == userId && e.CourseId == courseId, ct);
        var courseJustCompleted = false;

        if (enrollment is not null && publishedLessonIds.Count > 0 && totalCompleted >= publishedLessonIds.Count && enrollment.CompletedAt is null)
        {
            enrollment.CompletedAt = now;
            courseJustCompleted = true;
        }

        await db.SaveChangesAsync(ct);

        var notifications = new List<NotificationMessage>();
        if (courseJustCompleted)
        {
            notifications.Add(new NotificationMessage(
                userId,
                NotificationCategories.Learning,
                $"Hoàn thành khóa học: {courseTitle}",
                "Chúc mừng bạn đã hoàn thành 100% bài học trong khóa học này!",
                $"/app/courses/{courseId}"));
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

    private static int CountConsecutiveFails(IReadOnlyList<QuizAttempt> submittedDescending)
    {
        var count = 0;
        foreach (var item in submittedDescending)
        {
            if (item.IsPassed)
            {
                break;
            }
            count++;
        }
        return count;
    }

    private static DateTimeOffset? ComputeNextAttemptAt(
        IReadOnlyList<QuizAttempt> submittedDescending,
        int consecutiveFails)
    {
        if (consecutiveFails < CooldownThresholdFails || submittedDescending.Count == 0)
        {
            return null;
        }

        var lastSubmittedAt = submittedDescending[0].SubmittedAt ?? submittedDescending[0].StartedAt;
        var cooldownUntil = lastSubmittedAt.AddSeconds(CooldownSeconds);
        return cooldownUntil > DateTimeOffset.UtcNow ? cooldownUntil : null;
    }

    private static List<QuizReviewItemDto> BuildReviewItemsFromAttempt(
        QuizAttempt attempt,
        IReadOnlyList<QuizQuestion> questions)
    {
        var drawnIds = DeserializeGuidList(attempt.QuestionIdsJson);
        var answerMap = string.IsNullOrWhiteSpace(attempt.AnswersJson)
            ? new Dictionary<Guid, Guid>()
            : JsonSerializer.Deserialize<Dictionary<Guid, Guid>>(attempt.AnswersJson) ?? new Dictionary<Guid, Guid>();
        var questionMap = questions.ToDictionary(q => q.Id);
        var items = new List<QuizReviewItemDto>();

        foreach (var qId in drawnIds)
        {
            if (!questionMap.TryGetValue(qId, out var q))
            {
                continue;
            }

            var correctOption = q.Options.FirstOrDefault(o => o.IsCorrect);
            if (correctOption is null)
            {
                continue;
            }

            answerMap.TryGetValue(qId, out var selectedOptionId);
            Guid? selected = selectedOptionId != Guid.Empty ? selectedOptionId : null;
            items.Add(new QuizReviewItemDto(
                q.Id,
                q.ContentMarkdown,
                selected,
                correctOption.Id,
                selected.HasValue && selected.Value == correctOption.Id,
                q.Explanation,
                q.RelatedLessonId,
                q.RelatedLesson?.Title));
        }

        return items;
    }

    private static List<Guid> DeserializeGuidList(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        return JsonSerializer.Deserialize<List<Guid>>(json) ?? [];
    }

    private static int GetDeterministicShuffleKey(Guid attemptId, Guid questionId)
        => HashCode.Combine(attemptId, questionId);
}
