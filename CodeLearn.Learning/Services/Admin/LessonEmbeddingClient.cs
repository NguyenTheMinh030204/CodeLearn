using System.Net.Http.Json;
using System.Text.Json;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Learning.Services.Admin;

public interface ILessonEmbeddingClient
{
    Task<float[]> GenerateEmbeddingAsync(
        string baseUrl,
        string apiKey,
        string content,
        int expectedDimensions,
        CancellationToken ct = default);
}

public sealed class LessonEmbeddingClient(HttpClient httpClient) : ILessonEmbeddingClient
{
    public async Task<float[]> GenerateEmbeddingAsync(
        string baseUrl,
        string apiKey,
        string content,
        int expectedDimensions,
        CancellationToken ct = default)
    {
        var separator = baseUrl.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        var endpoint = $"{baseUrl}{separator}key={Uri.EscapeDataString(apiKey)}";

        using var response = await httpClient.PostAsJsonAsync(
            endpoint,
            new
            {
                content = new { parts = new[] { new { text = content } } },
                outputDimensionality = expectedDimensions
            },
            ct);

        if (!response.IsSuccessStatusCode)
        {
            throw new AppException(
                "Nhà cung cấp Embedding trả về lỗi khi vector hóa bài học.",
                503,
                "EMBEDDING_PROVIDER_ERROR");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

        if (!doc.RootElement.TryGetProperty("embedding", out var embEl) ||
            !embEl.TryGetProperty("values", out var valuesEl) ||
            valuesEl.ValueKind != JsonValueKind.Array)
        {
            throw new AppException(
                "Phản hồi từ dịch vụ Embedding không đúng định dạng.",
                503,
                "EMBEDDING_PROVIDER_ERROR");
        }

        var values = valuesEl.EnumerateArray().Select(e => e.GetSingle()).ToArray();
        if (values.Length != expectedDimensions)
        {
            throw new AppException(
                $"Kích thước vector trả về ({values.Length}) không khớp chuẩn hệ thống ({expectedDimensions}).",
                503,
                "EMBEDDING_DIMENSION_MISMATCH");
        }

        return values;
    }
}
