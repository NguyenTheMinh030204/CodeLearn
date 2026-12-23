namespace CodeLearn.Learning.DTOs.Client;

public sealed record QuizOptionClientDto(
    Guid Id,
    string Content);

public sealed record QuizQuestionClientDto(
    Guid Id,
    string ContentMarkdown,
    IReadOnlyList<QuizOptionClientDto> Options);

public sealed record QuizReviewHintDto(
    Guid LessonId,
    string LessonTitle,
    int WrongCount);

public sealed record QuizReviewItemDto(
    Guid QuestionId,
    string ContentMarkdown,
    Guid? SelectedOptionId,
    Guid CorrectOptionId,
    bool IsCorrect,
    string? Explanation,
    Guid? RelatedLessonId,
    string? RelatedLessonTitle);

public sealed record QuizStateDto(
    Guid LessonId,
    int PassScorePercent,
    int TotalPoolQuestions,
    int QuestionCountPerAttempt,
    bool IsCompleted,
    int BestScorePercent,
    int AttemptCount,
    int ConsecutiveFailCount,
    DateTimeOffset? NextAttemptAt,
    Guid? ActiveAttemptId,
    IReadOnlyList<QuizQuestionClientDto> Questions,
    IReadOnlyList<QuizReviewItemDto>? LastPassedReview);

public sealed record SubmitQuizAnswerRequest(
    Guid QuestionId,
    Guid SelectedOptionId);

public sealed record SubmitQuizRequest(
    Guid AttemptId,
    IReadOnlyList<SubmitQuizAnswerRequest> Answers);

public sealed record SubmitQuizResultDto(
    Guid AttemptId,
    int CorrectCount,
    int TotalQuestions,
    int ScorePercent,
    int PassScorePercent,
    bool Passed,
    DateTimeOffset? NextAttemptAt,
    IReadOnlyList<QuizReviewHintDto> ReviewHints,
    IReadOnlyList<QuizReviewItemDto>? ReviewItems);
