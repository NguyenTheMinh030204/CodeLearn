using CodeLearn.Shared.Entities;

namespace CodeLearn.Judge.Entities;

public sealed class Problem : BaseEntity, IAuditableEntity
{
    public Guid CategoryId { get; set; }
    public string Scope { get; set; } = "Practice";
    public Guid? LessonId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string DescriptionMarkdown { get; set; } = string.Empty;
    public string Difficulty { get; set; } = "Easy";
    public int TimeLimitMs { get; set; } = 2000;
    public int MemoryLimitKb { get; set; } = 262144;
    public string ProblemType { get; set; } = "Algorithm";
    public string? SqlInitScript { get; set; }
    public int? AttemptDurationMinutes { get; set; }
    public bool IsPublished { get; set; } = true;
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<ProblemLanguage> ProblemLanguages { get; set; } = [];
    public ICollection<TestCase> TestCases { get; set; } = [];
    public ICollection<Submission> Submissions { get; set; } = [];
}
