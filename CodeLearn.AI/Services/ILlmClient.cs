namespace CodeLearn.AI.Services;

public sealed record LlmChatTurn(string Role, string Content);

public sealed record LlmCompletionRequest(
    string SystemInstruction,
    IReadOnlyList<LlmChatTurn> History,
    string UserPrompt,
    int MaxOutputTokens);

public sealed record LlmCompletionResult(
    string Content,
    int TotalTokens);

public sealed record LlmStreamChunk(
    string? TextDelta,
    int? TotalTokens = null);

public interface ILlmClient
{
    Task<LlmCompletionResult> GenerateReplyAsync(
        LlmCompletionRequest request,
        CancellationToken ct = default);

    IAsyncEnumerable<LlmStreamChunk> StreamReplyAsync(
        LlmCompletionRequest request,
        CancellationToken ct = default);
}
