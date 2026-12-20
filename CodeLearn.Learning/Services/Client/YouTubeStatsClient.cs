using System.Text.Json;
using System.Xml;
using CodeLearn.Shared.Caching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CodeLearn.Learning.Services.Client;

public sealed record YouTubeVideoStats(
    string? DurationText,
    long? ViewCount,
    long? LikeCount,
    long? CommentCount);

public interface IYouTubeStatsClient
{
    Task<Dictionary<string, YouTubeVideoStats>> FetchVideoStatsAsync(
        IReadOnlyList<string> videoIds,
        CancellationToken ct = default);
}

public sealed class YouTubeStatsClient(
    HttpClient httpClient,
    IRedisCacheService cache,
    IConfiguration configuration,
    ILogger<YouTubeStatsClient> logger) : IYouTubeStatsClient
{
    public async Task<Dictionary<string, YouTubeVideoStats>> FetchVideoStatsAsync(
        IReadOnlyList<string> videoIds,
        CancellationToken ct = default)
    {
        var result = new Dictionary<string, YouTubeVideoStats>(StringComparer.Ordinal);
        if (videoIds.Count == 0)
        {
            return result;
        }

        var apiKey = configuration["YouTube:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            logger.LogWarning("Chưa cấu hình YouTube:ApiKey nên bỏ qua lấy thống kê YouTube.");
            return result;
        }

        var missingIds = new List<string>();
        foreach (var id in videoIds)
        {
            try
            {
                var cached = await cache.GetAsync($"youtube:video:{id}");
                if (!string.IsNullOrWhiteSpace(cached))
                {
                    var parsed = JsonSerializer.Deserialize<YouTubeVideoStats>(cached);
                    if (parsed is not null)
                    {
                        result[id] = parsed;
                        continue;
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Redis lỗi thì bỏ qua cache và gọi thẳng YouTube API.
            }

            missingIds.Add(id);
        }

        if (missingIds.Count == 0)
        {
            return result;
        }

        try
        {
            var idsParam = Uri.EscapeDataString(string.Join(",", missingIds));
            var url = $"https://www.googleapis.com/youtube/v3/videos?part=statistics,contentDetails&id={idsParam}&key={Uri.EscapeDataString(apiKey)}";

            using var response = await httpClient.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                logger.LogWarning("YouTube API trả về {StatusCode}: {Body}", (int)response.StatusCode, body);
                return result;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

            if (!doc.RootElement.TryGetProperty("items", out var items))
            {
                return result;
            }

            foreach (var item in items.EnumerateArray())
            {
                var id = item.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
                if (string.IsNullOrWhiteSpace(id)) continue;

                string? durationText = null;
                if (item.TryGetProperty("contentDetails", out var details) &&
                    details.TryGetProperty("duration", out var durProp))
                {
                    durationText = FormatIsoDuration(durProp.GetString());
                }

                long? views = null;
                long? likes = null;
                long? comments = null;
                if (item.TryGetProperty("statistics", out var stats))
                {
                    views = ParseLongProp(stats, "viewCount");
                    likes = ParseLongProp(stats, "likeCount");
                    comments = ParseLongProp(stats, "commentCount");
                }

                var entry = new YouTubeVideoStats(durationText, views, likes, comments);
                result[id] = entry;

                try
                {
                    await cache.SetAsync($"youtube:video:{id}", JsonSerializer.Serialize(entry), TimeSpan.FromHours(6));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Lỗi ghi cache không ảnh hưởng dữ liệu trả về.
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Không thể lấy thống kê YouTube từ API bên ngoài.");
        }

        return result;
    }

    private static long? ParseLongProp(JsonElement obj, string propName)
    {
        if (!obj.TryGetProperty(propName, out var prop)) return null;
        return long.TryParse(prop.GetString(), out var value) ? value : null;
    }

    private static string? FormatIsoDuration(string? isoDuration)
    {
        if (string.IsNullOrWhiteSpace(isoDuration)) return null;
        try
        {
            var ts = XmlConvert.ToTimeSpan(isoDuration);
            return ts.TotalHours >= 1
                ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
                : $"{ts.Minutes:D2}:{ts.Seconds:D2}";
        }
        catch
        {
            return null;
        }
    }
}
