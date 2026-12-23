using CodeLearn.Learning.DTOs.Client;

namespace CodeLearn.Learning.Services.Client;

public interface IQuizService
{
    Task<QuizStateDto> GetQuizStateAsync(Guid userId, bool isAdmin, Guid lessonId, CancellationToken ct = default);
    Task<SubmitQuizResultDto> SubmitQuizAsync(Guid userId, bool isAdmin, Guid lessonId, SubmitQuizRequest request, CancellationToken ct = default);
}
