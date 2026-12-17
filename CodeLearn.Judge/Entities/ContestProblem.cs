namespace CodeLearn.Judge.Entities;

public sealed class ContestProblem
{
    public Guid ContestId { get; set; }
    public Guid ProblemId { get; set; }
    public string Label { get; set; } = string.Empty;
    public int OrderIndex { get; set; }
    public int Points { get; set; } = 100;

    public Contest Contest { get; set; } = null!;
    public Problem Problem { get; set; } = null!;
}
