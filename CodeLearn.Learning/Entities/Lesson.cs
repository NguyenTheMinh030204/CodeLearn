using CodeLearn.Shared.Entities;

namespace CodeLearn.Learning.Entities;

// Bài học vừa chứa nội dung Markdown/Video vừa theo dõi trạng thái đồng bộ embedding cho RAG.
public sealed class Lesson : BaseEntity, IAuditableEntity
{
    public Guid ChapterId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string ContentMarkdown { get; set; } = string.Empty;
    public string? VideoUrl { get; set; }
    public int? DurationMinutes { get; set; }
    public int OrderIndex { get; set; }
    public string LessonType { get; set; } = "Theory";
    public Guid? ProblemId { get; set; }
    public int PassScorePercent { get; set; } = 80;
    public int? QuizQuestionCount { get; set; }
    public bool IsPublished { get; set; } = true;
    public string EmbeddingStatus { get; set; } = "Pending";
    public DateTimeOffset? LastEmbeddedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Chapter Chapter { get; set; } = null!;
    public ICollection<LearningResource> LearningResources { get; set; } = [];
    public ICollection<LessonProgress> LessonProgresses { get; set; } = [];
    public ICollection<QuizQuestion> QuizQuestions { get; set; } = [];
    public ICollection<QuizAttempt> QuizAttempts { get; set; } = [];
}
