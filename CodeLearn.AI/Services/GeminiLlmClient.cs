using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CodeLearn.AI.Options;
using CodeLearn.Shared.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodeLearn.AI.Services;

public sealed class GeminiLlmClient(
    HttpClient httpClient,
    IOptions<AiOptions> options,
    ILogger<GeminiLlmClient> logger) : ILlmClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly AiOptions _options = options.Value;

    public async Task<LlmCompletionResult> GenerateReplyAsync(
        LlmCompletionRequest request,
        CancellationToken ct = default)
    {
        EnsureConfigured();

        var payload = BuildRequestPayload(request);
        var baseUrl = _options.BaseUrl.TrimEnd('/');
        var url = $"{baseUrl}/models/{Uri.EscapeDataString(_options.Model)}:generateContent?key={Uri.EscapeDataString(_options.ApiKey)}";

        using var response = await httpClient.PostAsJsonAsync(url, payload, JsonOptions, ct);
        await EnsureSuccessAsync(response, ct);

        var parsed = await response.Content.ReadFromJsonAsync<GeminiGenerateContentResponse>(JsonOptions, ct);
        var text = ExtractCandidateText(parsed);

        if (string.IsNullOrWhiteSpace(text))
        {
            throw new AppException(
                "AI không trả về nội dung hợp lệ. Vui lòng thử diễn đạt lại câu hỏi.",
                (int)HttpStatusCode.BadGateway,
                "AI_EMPTY_RESPONSE");
        }

        var totalTokens = parsed?.UsageMetadata?.TotalTokenCount ?? 0;
        return new LlmCompletionResult(text.Trim(), totalTokens);
    }

    public async IAsyncEnumerable<LlmStreamChunk> StreamReplyAsync(
        LlmCompletionRequest request,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        EnsureConfigured();

        var payload = BuildRequestPayload(request);
        var baseUrl = _options.BaseUrl.TrimEnd('/');
        var url = $"{baseUrl}/models/{Uri.EscapeDataString(_options.Model)}:streamGenerateContent?alt=sse&key={Uri.EscapeDataString(_options.ApiKey)}";

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json")
        };

        using var response = await httpClient.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, ct);
        await EnsureSuccessAsync(response, ct);

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        var hasAnyText = false;
        while (!ct.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line is null)
            {
                break;
            }

            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var data = line[5..].Trim();
            if (string.IsNullOrEmpty(data) || data == "[DONE]")
            {
                continue;
            }

            GeminiGenerateContentResponse? parsed;
            try
            {
                parsed = JsonSerializer.Deserialize<GeminiGenerateContentResponse>(data, JsonOptions);
            }
            catch (JsonException)
            {
                continue;
            }

            var delta = ExtractCandidateText(parsed);
            var totalTokens = parsed?.UsageMetadata?.TotalTokenCount;

            if (!string.IsNullOrEmpty(delta))
            {
                hasAnyText = true;
                yield return new LlmStreamChunk(delta, totalTokens);
            }
            else if (totalTokens is not null)
            {
                yield return new LlmStreamChunk(null, totalTokens);
            }
        }

        if (!hasAnyText && !ct.IsCancellationRequested)
        {
            throw new AppException(
                "AI không trả về nội dung hợp lệ. Vui lòng thử diễn đạt lại câu hỏi.",
                (int)HttpStatusCode.BadGateway,
                "AI_EMPTY_RESPONSE");
        }
    }

    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            throw new AppException(
                "Hệ thống AI chưa được cấu hình API Key.",
                (int)HttpStatusCode.ServiceUnavailable,
                "AI_NOT_CONFIGURED");
        }
    }

    private static GeminiGenerateContentRequest BuildRequestPayload(LlmCompletionRequest request)
    {
        var contents = new List<GeminiContent>(request.History.Count + 1);
        foreach (var turn in request.History)
        {
            var role = turn.Role.Equals("Assistant", StringComparison.OrdinalIgnoreCase) ? "model" : "user";
            contents.Add(new GeminiContent(role, [new GeminiPart(turn.Content)]));
        }
        contents.Add(new GeminiContent("user", [new GeminiPart(request.UserPrompt)]));

        return new GeminiGenerateContentRequest(
            SystemInstruction: new GeminiContent("user", [new GeminiPart(request.SystemInstruction)]),
            Contents: contents,
            GenerationConfig: new GeminiGenerationConfig(
                MaxOutputTokens: request.MaxOutputTokens,
                Temperature: 0.4));
    }

    private async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var errorBody = await response.Content.ReadAsStringAsync(ct);
        logger.LogWarning("Gemini API trả về mã lỗi {StatusCode}: {Body}", (int)response.StatusCode, errorBody);

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new AppException(
                "Dịch vụ AI đang quá tải tạm thời. Vui lòng thử lại sau ít phút.",
                (int)HttpStatusCode.TooManyRequests,
                "AI_UPSTREAM_RATE_LIMIT");
        }

        throw new AppException(
            "Không thể kết nối tới dịch vụ AI lúc này.",
            (int)HttpStatusCode.BadGateway,
            "AI_UPSTREAM_ERROR");
    }

    private static string? ExtractCandidateText(GeminiGenerateContentResponse? parsed)
    {
        var parts = parsed?.Candidates?.FirstOrDefault()?.Content?.Parts;
        if (parts is null || parts.Count == 0)
        {
            return null;
        }

        if (parts.Count == 1)
        {
            return parts[0].Text;
        }

        var sb = new StringBuilder();
        foreach (var part in parts)
        {
            if (!string.IsNullOrEmpty(part.Text))
            {
                sb.Append(part.Text);
            }
        }
        return sb.Length > 0 ? sb.ToString() : null;
    }

    private sealed record GeminiGenerateContentRequest(
        GeminiContent SystemInstruction,
        IReadOnlyList<GeminiContent> Contents,
        GeminiGenerationConfig GenerationConfig);

    private sealed record GeminiContent(string Role, IReadOnlyList<GeminiPart> Parts);

    private sealed record GeminiPart(string Text);

    private sealed record GeminiGenerationConfig(int MaxOutputTokens, double Temperature);

    private sealed record GeminiGenerateContentResponse(
        IReadOnlyList<GeminiCandidate>? Candidates,
        GeminiUsageMetadata? UsageMetadata);

    private sealed record GeminiCandidate(GeminiContent? Content);

    private sealed record GeminiUsageMetadata(int TotalTokenCount);
}
