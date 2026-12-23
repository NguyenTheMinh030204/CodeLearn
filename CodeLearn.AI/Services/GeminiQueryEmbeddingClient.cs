using System.Net.Http.Json;
using System.Text.Json;
using CodeLearn.AI.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodeLearn.AI.Services;

public interface IQueryEmbeddingClient
{
    Task<float[]?> TryGenerateQueryEmbeddingAsync(string query, CancellationToken ct = default);
}

public sealed class GeminiQueryEmbeddingClient(
    HttpClient httpClient,
    IOptions<AiOptions> options,
    ILogger<GeminiQueryEmbeddingClient> logger) : IQueryEmbeddingClient
{
    private readonly AiOptions _options = options.Value;

    public async Task<float[]?> TryGenerateQueryEmbeddingAsync(string query, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey) || string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        var baseUrl = _options.BaseUrl.TrimEnd('/');
        var url = $"{baseUrl}/models/{Uri.EscapeDataString(_options.EmbeddingModel)}:embedContent?key={Uri.EscapeDataString(_options.ApiKey)}";

        try
        {
            using var response = await httpClient.PostAsJsonAsync(
                url,
                new
                {
                    content = new { parts = new[] { new { text = query.Trim() } } },
                    outputDimensionality = _options.EmbeddingDimensions
                },
                ct);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Gemini Embedding trả về mã lỗi {StatusCode} khi truy vấn RAG.", (int)response.StatusCode);
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

            if (!doc.RootElement.TryGetProperty("embedding", out var embEl) ||
                !embEl.TryGetProperty("values", out var valuesEl) ||
                valuesEl.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var vector = valuesEl.EnumerateArray().Select(e => e.GetSingle()).ToArray();
            return vector.Length == _options.EmbeddingDimensions ? vector : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // Không chặn luồng chat nếu bước truy vấn vector RAG gặp sự cố tạm thời.
            logger.LogWarning(ex, "Không thể tạo query embedding cho RAG, bỏ qua bước truy vấn vector.");
            return null;
        }
    }
}
