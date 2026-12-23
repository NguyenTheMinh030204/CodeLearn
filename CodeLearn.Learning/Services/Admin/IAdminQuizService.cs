using CodeLearn.Learning.DTOs.Admin;

namespace CodeLearn.Learning.Services.Admin;

public interface IAdminQuizService
{
    Task<IReadOnlyList<AdminQuizQuestionDto>> GetQuestionsAsync(Guid lessonId, CancellationToken ct = default);
    Task<AdminQuizQuestionDto> CreateQuestionAsync(Guid lessonId, UpsertQuizQuestionRequest request, CancellationToken ct = default);
    Task<AdminQuizQuestionDto> UpdateQuestionAsync(Guid questionId, UpsertQuizQuestionRequest request, CancellationToken ct = default);
    Task DeleteQuestionAsync(Guid questionId, CancellationToken ct = default);
}
