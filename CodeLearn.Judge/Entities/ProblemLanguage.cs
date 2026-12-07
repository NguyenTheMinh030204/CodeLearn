namespace CodeLearn.Judge.Entities;

public sealed class ProblemLanguage
{
    public Guid ProblemId { get; set; }
    public Guid LanguageId { get; set; }
    public string? StarterCode { get; set; }

    public Problem Problem { get; set; } = null!;
    public ProgrammingLanguage Language { get; set; } = null!;
}
