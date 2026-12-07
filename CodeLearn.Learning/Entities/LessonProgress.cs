namespace CodeLearn.Learning.Entities;

public sealed class LessonProgress
{
    public Guid UserId { get; set; }
    public Guid LessonId { get; set; }
    public bool IsCompleted { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset LastAccessedAt { get; set; }

    public Lesson Lesson { get; set; } = null!;
}
