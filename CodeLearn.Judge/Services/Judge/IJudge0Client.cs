namespace CodeLearn.Judge.Services.Judge;

public sealed record Judge0ExecutionRequest(
    int Judge0LanguageId,
    string SourceCode,
    string Stdin,
    string? ExpectedOutput,
    int TimeLimitMs,
    int MemoryLimitKb);

public sealed record Judge0ExecutionResult(
    string? Token,
    string Status,
    string Stdout,
    string? Stderr,
    string? CompileOutput,
    string? Message,
    int ExecutionTimeMs,
    int MemoryUsedKb);

public interface IJudge0Client
{
    Task<Judge0ExecutionResult> ExecuteAsync(Judge0ExecutionRequest request, CancellationToken ct = default);
}
