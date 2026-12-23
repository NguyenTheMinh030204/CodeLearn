using CodeLearn.Shared.Entities;

namespace CodeLearn.Learning.Entities;

public sealed class QuizAttempt : BaseEntity
{
    public Guid UserId { get; set; }
    public Guid LessonId { get; set; }
    public string Status { get; set; } = "InProgress";
    // Lưu danh sách questionId đã bốc ngẫu nhiên cho lượt thi, tránh F5 để đổi đề.
    public string QuestionIdsJson { get; set; } = "[]";
    public string? AnswersJson { get; set; }
    public int CorrectCount { get; set; }
    public int TotalQuestions { get; set; }
    public int ScorePercent { get; set; }
    public bool IsPassed { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }

    public Lesson Lesson { get; set; } = null!;
}
