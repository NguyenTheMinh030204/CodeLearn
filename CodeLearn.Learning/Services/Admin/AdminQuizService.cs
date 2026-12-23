using CodeLearn.Learning.Data;
using CodeLearn.Learning.DTOs.Admin;
using CodeLearn.Learning.Entities;
using CodeLearn.Shared.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Learning.Services.Admin;

public sealed class AdminQuizService(ILearningDbContext db) : IAdminQuizService
{
    public async Task<IReadOnlyList<AdminQuizQuestionDto>> GetQuestionsAsync(Guid lessonId, CancellationToken ct = default)
    {
        await EnsureQuizLessonExistsAsync(lessonId, ct);

        return await db.QuizQuestions
            .AsNoTracking()
            .Where(q => q.LessonId == lessonId)
            .OrderBy(q => q.OrderIndex)
            .ThenBy(q => q.CreatedAt)
            .Select(q => new AdminQuizQuestionDto(
                q.Id,
                q.LessonId,
                q.RelatedLessonId,
                q.RelatedLesson != null ? q.RelatedLesson.Title : null,
                q.ContentMarkdown,
                q.Explanation,
                q.OrderIndex,
                q.IsActive,
                q.Options
                    .OrderBy(o => o.OrderIndex)
                    .Select(o => new AdminQuizOptionDto(o.Id, o.Content, o.IsCorrect, o.OrderIndex))
                    .ToList(),
                q.CreatedAt,
                q.UpdatedAt))
            .ToListAsync(ct);
    }

    public async Task<AdminQuizQuestionDto> CreateQuestionAsync(
        Guid lessonId,
        UpsertQuizQuestionRequest request,
        CancellationToken ct = default)
    {
        var chapterId = await EnsureQuizLessonExistsAsync(lessonId, ct);
        await ValidateQuestionRequestAsync(chapterId, lessonId, request, ct);

        var question = new QuizQuestion
        {
            LessonId = lessonId,
            RelatedLessonId = request.RelatedLessonId,
            ContentMarkdown = request.ContentMarkdown.Trim(),
            Explanation = string.IsNullOrWhiteSpace(request.Explanation) ? null : request.Explanation.Trim(),
            OrderIndex = request.OrderIndex,
            IsActive = request.IsActive,
            Options = request.Options
                .Select((o, idx) => new QuizOption
                {
                    Content = o.Content.Trim(),
                    IsCorrect = o.IsCorrect,
                    OrderIndex = o.OrderIndex > 0 ? o.OrderIndex : idx + 1
                })
                .ToList()
        };

        db.QuizQuestions.Add(question);
        await db.SaveChangesAsync(ct);

        return await GetQuestionByIdAsync(question.Id, ct);
    }

    public async Task<AdminQuizQuestionDto> UpdateQuestionAsync(
        Guid questionId,
        UpsertQuizQuestionRequest request,
        CancellationToken ct = default)
    {
        var question = await db.QuizQuestions
            .Include(q => q.Options)
            .Include(q => q.Lesson)
            .FirstOrDefaultAsync(q => q.Id == questionId, ct)
            ?? throw new NotFoundException("Không tìm thấy câu hỏi Quiz.", "QUIZ_QUESTION_NOT_FOUND");

        await ValidateQuestionRequestAsync(question.Lesson.ChapterId, question.LessonId, request, ct);

        question.RelatedLessonId = request.RelatedLessonId;
        question.ContentMarkdown = request.ContentMarkdown.Trim();
        question.Explanation = string.IsNullOrWhiteSpace(request.Explanation) ? null : request.Explanation.Trim();
        question.OrderIndex = request.OrderIndex;
        question.IsActive = request.IsActive;

        db.QuizOptions.RemoveRange(question.Options);
        question.Options = request.Options
            .Select((o, idx) => new QuizOption
            {
                QuestionId = question.Id,
                Content = o.Content.Trim(),
                IsCorrect = o.IsCorrect,
                OrderIndex = o.OrderIndex > 0 ? o.OrderIndex : idx + 1
            })
            .ToList();

        await db.SaveChangesAsync(ct);

        return await GetQuestionByIdAsync(question.Id, ct);
    }

    public async Task DeleteQuestionAsync(Guid questionId, CancellationToken ct = default)
    {
        var question = await db.QuizQuestions.FirstOrDefaultAsync(q => q.Id == questionId, ct)
            ?? throw new NotFoundException("Không tìm thấy câu hỏi Quiz.", "QUIZ_QUESTION_NOT_FOUND");

        db.QuizQuestions.Remove(question);
        await db.SaveChangesAsync(ct);
    }

    private async Task<Guid> EnsureQuizLessonExistsAsync(Guid lessonId, CancellationToken ct)
    {
        var lesson = await db.Lessons
            .AsNoTracking()
            .Where(l => l.Id == lessonId && l.Chapter.Course.DeletedAt == null)
            .Select(l => new { l.ChapterId, l.LessonType })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy bài học.", "LESSON_NOT_FOUND");

        if (!string.Equals(lesson.LessonType, "Quiz", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException("Chỉ có thể quản lý câu hỏi cho bài học có loại là Quiz.", 400, "NOT_A_QUIZ_LESSON");
        }

        return lesson.ChapterId;
    }

    private async Task ValidateQuestionRequestAsync(
        Guid chapterId,
        Guid quizLessonId,
        UpsertQuizQuestionRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.ContentMarkdown))
        {
            throw new AppException("Nội dung câu hỏi không được để trống.", 400, "VALIDATION_ERROR");
        }

        if (request.Options is null || request.Options.Count < 2 || request.Options.Count > 6)
        {
            throw new AppException("Mỗi câu hỏi phải có từ 2 đến 6 đáp án.", 400, "VALIDATION_ERROR");
        }

        if (request.Options.Any(o => string.IsNullOrWhiteSpace(o.Content)))
        {
            throw new AppException("Nội dung đáp án không được để trống.", 400, "VALIDATION_ERROR");
        }

        var correctCount = request.Options.Count(o => o.IsCorrect);
        if (correctCount != 1)
        {
            throw new AppException("Mỗi câu hỏi trắc nghiệm phải có đúng 1 đáp án đúng.", 400, "VALIDATION_ERROR");
        }

        if (request.RelatedLessonId.HasValue)
        {
            if (request.RelatedLessonId.Value == quizLessonId)
            {
                throw new AppException("Bài học liên quan không thể là chính bài Quiz.", 400, "VALIDATION_ERROR");
            }

            var validRelated = await db.Lessons
                .AsNoTracking()
                .AnyAsync(l => l.Id == request.RelatedLessonId.Value && l.ChapterId == chapterId, ct);

            if (!validRelated)
            {
                throw new NotFoundException("Bài học liên quan phải thuộc cùng chương học.", "RELATED_LESSON_NOT_FOUND");
            }
        }
    }

    private async Task<AdminQuizQuestionDto> GetQuestionByIdAsync(Guid questionId, CancellationToken ct)
    {
        return await db.QuizQuestions
            .AsNoTracking()
            .Where(q => q.Id == questionId)
            .Select(q => new AdminQuizQuestionDto(
                q.Id,
                q.LessonId,
                q.RelatedLessonId,
                q.RelatedLesson != null ? q.RelatedLesson.Title : null,
                q.ContentMarkdown,
                q.Explanation,
                q.OrderIndex,
                q.IsActive,
                q.Options
                    .OrderBy(o => o.OrderIndex)
                    .Select(o => new AdminQuizOptionDto(o.Id, o.Content, o.IsCorrect, o.OrderIndex))
                    .ToList(),
                q.CreatedAt,
                q.UpdatedAt))
            .FirstAsync(ct);
    }
}
