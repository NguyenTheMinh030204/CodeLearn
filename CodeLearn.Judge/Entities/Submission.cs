using CodeLearn.Shared.Entities;

namespace CodeLearn.Judge.Entities;

public sealed class Submission : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public Guid UserId { get; set; }
    public Guid ProblemId { get; set; }
    public Guid LanguageId { get; set; }
    public Guid? ContestId { get; set; }
    public string SourceCode { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public int? ExecutionTimeMs { get; set; }
    public int? MemoryUsedKb { get; set; }
    public string? CompileOutput { get; set; }
    public string? ErrorMessage { get; set; }
    public bool IsOvertime { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
    public DateTimeOffset? JudgedAt { get; set; }

    public Problem Problem { get; set; } = null!;
    public ProgrammingLanguage Language { get; set; } = null!;
    public ICollection<SubmissionTestResult> TestResults { get; set; } = [];
}
