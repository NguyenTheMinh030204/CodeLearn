using CodeLearn.Shared.Entities;

namespace CodeLearn.Learning.Entities;

public sealed class QuizOption : BaseEntity
{
    public Guid QuestionId { get; set; }
    public string Content { get; set; } = string.Empty;
    public bool IsCorrect { get; set; }
    public int OrderIndex { get; set; }

    public QuizQuestion Question { get; set; } = null!;
}
