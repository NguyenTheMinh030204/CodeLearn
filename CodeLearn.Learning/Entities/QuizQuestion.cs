using CodeLearn.Shared.Entities;

namespace CodeLearn.Learning.Entities;

public sealed class QuizQuestion : BaseEntity, IAuditableEntity
{
    public Guid LessonId { get; set; }
    // Trỏ tới bài học liên quan trong chương để gợi ý ôn lại khi trả lời sai mà không lộ đáp án.
    public Guid? RelatedLessonId { get; set; }
    public string ContentMarkdown { get; set; } = string.Empty;
    public string? Explanation { get; set; }
    public int OrderIndex { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Lesson Lesson { get; set; } = null!;
    public Lesson? RelatedLesson { get; set; }
    public ICollection<QuizOption> Options { get; set; } = [];
}
