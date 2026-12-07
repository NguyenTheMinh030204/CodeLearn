using CodeLearn.Shared.Entities;

namespace CodeLearn.Learning.Entities;

public sealed class LearningResource : BaseEntity
{
    public Guid LessonId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ResourceType { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public long? FileSizeBytes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Lesson Lesson { get; set; } = null!;
}
