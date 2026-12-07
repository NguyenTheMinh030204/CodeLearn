using CodeLearn.Shared.Entities;

namespace CodeLearn.Judge.Entities;

public sealed class TestCase : BaseEntity
{
    public Guid ProblemId { get; set; }
    public string Input { get; set; } = string.Empty;
    public string ExpectedOutput { get; set; } = string.Empty;
    public bool IsSample { get; set; }
    public string? Explanation { get; set; }
    public int OrderIndex { get; set; } = 1;

    public Problem Problem { get; set; } = null!;
}
