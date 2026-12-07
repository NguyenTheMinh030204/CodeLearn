using CodeLearn.Shared.Entities;

namespace CodeLearn.Judge.Entities;

public sealed class SubmissionTestResult : BaseEntity
{
    public Guid SubmissionId { get; set; }
    public Guid TestCaseId { get; set; }
    public string? Judge0Token { get; set; }
    public string Status { get; set; } = string.Empty;
    public int? ExecutionTimeMs { get; set; }
    public int? MemoryUsedKb { get; set; }
    public string? ActualOutput { get; set; }
    public string? Stderr { get; set; }

    public Submission Submission { get; set; } = null!;
    public TestCase TestCase { get; set; } = null!;
}
