using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CodeLearn.Shared.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodeLearn.Judge.Services.Judge;

public sealed class Judge0Client(
    HttpClient httpClient,
    IOptions<Judge0Options> options,
    ILogger<Judge0Client> logger) : IJudge0Client
{
    private const int MinRlimitAsKb = 512000;
    private const int MaxRlimitAsKb = 4096000;
    private const int MaxPollAttempts = 30;
    private const int MaxConsecutivePollErrors = 3;

    private readonly Judge0Options _options = options.Value;

    public async Task<Judge0ExecutionResult> ExecuteAsync(
        Judge0ExecutionRequest request,
        CancellationToken ct = default)
    {
        var baseUrl = _options.BaseUrl.TrimEnd('/');
        var submitUrl = $"{baseUrl}/submissions?base64_encoded=true&wait=true";

        // Giữ sàn RLIMIT_AS 512 MB để JVM/Node cấp phát vùng nhớ ảo trên cgroup v2,
        // còn mức RAM thực tế (RSS) sẽ được kiểm tra chặt theo request.MemoryLimitKb trong MapStatus.
        var effectiveRlimitAsKb = Math.Clamp(Math.Max(request.MemoryLimitKb, MinRlimitAsKb), 16384, MaxRlimitAsKb);

        var payload = new Judge0SubmitPayload(
            LanguageId: request.Judge0LanguageId,
            SourceCode: EncodeBase64(request.SourceCode),
            Stdin: EncodeBase64(request.Stdin),
            ExpectedOutput: request.ExpectedOutput is null ? null : EncodeBase64(NormalizeLineEndings(request.ExpectedOutput)),
            CpuTimeLimit: Math.Clamp(request.TimeLimitMs / 1000.0, 0.5, 15.0),
            MemoryLimit: effectiveRlimitAsKb,
            EnablePerProcessAndThreadTimeLimit: true,
            EnablePerProcessAndThreadMemoryLimit: true);

        var json = JsonSerializer.Serialize(payload);
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, submitUrl)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        ApplyAuthHeader(httpRequest);

        Judge0ResponsePayload result;
        try
        {
            using var response = await httpClient.SendAsync(httpRequest, ct);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                logger.LogWarning("Judge0 trả về lỗi HTTP {StatusCode}: {Body}", (int)response.StatusCode, body);
                throw new AppException(
                    "Hệ thống chấm bài Judge0 gặp sự cố khi tiếp nhận mã nguồn.",
                    502,
                    "JUDGE_GATEWAY_ERROR");
            }

            result = await response.Content.ReadFromJsonAsync<Judge0ResponsePayload>(cancellationToken: ct)
                ?? throw new AppException("Phản hồi từ Judge0 không hợp lệ.", 502, "JUDGE_GATEWAY_ERROR");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Không thể kết nối tới Judge0 tại {BaseUrl}.", baseUrl);
            throw new AppException(
                "Máy chủ chấm bài Judge0 hiện không phản hồi. Vui lòng thử lại sau.",
                503,
                "JUDGE_SERVICE_UNAVAILABLE");
        }

        // Thăm dò lại với thời gian chờ tăng dần (~30s) khi Judge0 đưa bài vào hàng đợi.
        var attempts = 0;
        var consecutivePollErrors = 0;
        while (result.Status?.Id is 1 or 2 && !string.IsNullOrWhiteSpace(result.Token) && attempts < MaxPollAttempts)
        {
            attempts++;
            var delayMs = attempts switch
            {
                <= 5 => 400,
                <= 12 => 800,
                <= 20 => 1200,
                _ => 1500
            };
            await Task.Delay(delayMs, ct);

            using var pollReq = new HttpRequestMessage(
                HttpMethod.Get,
                $"{baseUrl}/submissions/{result.Token}?base64_encoded=true");
            ApplyAuthHeader(pollReq);

            try
            {
                using var pollRes = await httpClient.SendAsync(pollReq, ct);
                if (!pollRes.IsSuccessStatusCode)
                {
                    consecutivePollErrors++;
                    if (consecutivePollErrors >= MaxConsecutivePollErrors)
                    {
                        break;
                    }
                    continue;
                }

                consecutivePollErrors = 0;
                var polled = await pollRes.Content.ReadFromJsonAsync<Judge0ResponsePayload>(cancellationToken: ct);
                if (polled is not null)
                {
                    result = polled;
                }
            }
            catch (HttpRequestException ex)
            {
                consecutivePollErrors++;
                logger.LogWarning(ex, "Lỗi mạng thoáng qua khi thăm dò kết quả Judge0 (token {Token}, lần {Attempt}).", result.Token, attempts);
                if (consecutivePollErrors >= MaxConsecutivePollErrors)
                {
                    break;
                }
            }
        }

        var stdout = DecodeBase64(result.Stdout);
        var stderr = NullIfEmpty(DecodeBase64(result.Stderr));
        var compileOutput = NullIfEmpty(DecodeBase64(result.CompileOutput));
        var message = NullIfEmpty(DecodeBase64(result.Message));

        var timeMs = ParseTimeMs(result.Time);
        var memoryKb = result.Memory ?? 0;
        var status = MapStatus(result.Status?.Id ?? 13, stdout, request.ExpectedOutput, memoryKb, request.MemoryLimitKb);

        return new Judge0ExecutionResult(
            result.Token,
            status,
            stdout,
            stderr,
            compileOutput,
            message,
            timeMs,
            memoryKb);
    }

    public async Task<IReadOnlyList<Judge0LanguageItem>> GetLanguagesAsync(CancellationToken ct = default)
    {
        var baseUrl = _options.BaseUrl.TrimEnd('/');
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/languages");
        ApplyAuthHeader(httpRequest);

        List<Judge0LanguagePayload> items;
        try
        {
            using var response = await httpClient.SendAsync(httpRequest, ct);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                logger.LogWarning("Judge0 GET /languages trả về HTTP {StatusCode}: {Body}", (int)response.StatusCode, body);
                throw new AppException(
                    "Không thể tải danh sách ngôn ngữ từ máy chủ Judge0.",
                    502,
                    "JUDGE_GATEWAY_ERROR");
            }

            items = await response.Content.ReadFromJsonAsync<List<Judge0LanguagePayload>>(cancellationToken: ct)
                ?? [];
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Không thể kết nối tới Judge0 tại {BaseUrl} để lấy danh sách ngôn ngữ.", baseUrl);
            throw new AppException(
                "Máy chủ chấm bài Judge0 hiện không phản hồi. Vui lòng thử lại sau.",
                503,
                "JUDGE_SERVICE_UNAVAILABLE");
        }

        return items
            .Where(x => x.Id > 0 && !string.IsNullOrWhiteSpace(x.Name))
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => new Judge0LanguageItem(x.Id, x.Name!.Trim()))
            .ToList();
    }

    private void ApplyAuthHeader(HttpRequestMessage request)
    {
        if (!string.IsNullOrWhiteSpace(_options.AuthToken))
        {
            request.Headers.TryAddWithoutValidation("X-Auth-Token", _options.AuthToken);
        }
    }

    internal static string MapStatus(
        int statusId,
        string actualStdout,
        string? expectedOutput,
        int memoryKb = 0,
        int memoryLimitKb = 0)
    {
        if (statusId is 3 or 4 or 7 or 8 or 9 or 10 or 11 or 12 &&
            memoryLimitKb > 0 &&
            memoryKb > memoryLimitKb)
        {
            return "Memory Limit Exceeded";
        }

        return statusId switch
        {
            3 => expectedOutput is null || OutputsMatch(actualStdout, expectedOutput)
                ? "Accepted"
                : "Wrong Answer",
            4 => expectedOutput is not null && OutputsMatch(actualStdout, expectedOutput)
                ? "Accepted"
                : "Wrong Answer",
            5 => "Time Limit Exceeded",
            6 => "Compilation Error",
            7 or 8 or 9 or 10 or 11 or 12 => "Runtime Error",
            _ => "System Error"
        };
    }

    private static bool OutputsMatch(string actual, string expected)
    {
        var normActual = NormalizeLineEndings(actual).TrimEnd();
        var normExpected = NormalizeLineEndings(expected).TrimEnd();
        return string.Equals(normActual, normExpected, StringComparison.Ordinal);
    }

    private static string NormalizeLineEndings(string value)
        => value.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string EncodeBase64(string value)
        => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));

    private static string DecodeBase64(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        try
        {
            var bytes = Convert.FromBase64String(value);
            return Encoding.UTF8.GetString(bytes);
        }
        catch (FormatException)
        {
            return value;
        }
    }

    private static string? NullIfEmpty(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value;

    private static int ParseTimeMs(string? secondsText)
    {
        if (double.TryParse(secondsText, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
        {
            return Math.Max(0, (int)Math.Round(seconds * 1000));
        }
        return 0;
    }

    private sealed record Judge0SubmitPayload(
        [property: JsonPropertyName("language_id")] int LanguageId,
        [property: JsonPropertyName("source_code")] string SourceCode,
        [property: JsonPropertyName("stdin")] string Stdin,
        [property: JsonPropertyName("expected_output")] string? ExpectedOutput,
        [property: JsonPropertyName("cpu_time_limit")] double CpuTimeLimit,
        [property: JsonPropertyName("memory_limit")] int MemoryLimit,
        [property: JsonPropertyName("enable_per_process_and_thread_time_limit")] bool EnablePerProcessAndThreadTimeLimit,
        [property: JsonPropertyName("enable_per_process_and_thread_memory_limit")] bool EnablePerProcessAndThreadMemoryLimit);

    private sealed record Judge0ResponsePayload(
        [property: JsonPropertyName("token")] string? Token,
        [property: JsonPropertyName("stdout")] string? Stdout,
        [property: JsonPropertyName("stderr")] string? Stderr,
        [property: JsonPropertyName("compile_output")] string? CompileOutput,
        [property: JsonPropertyName("message")] string? Message,
        [property: JsonPropertyName("time")] string? Time,
        [property: JsonPropertyName("memory")] int? Memory,
        [property: JsonPropertyName("status")] Judge0StatusPayload? Status);

    private sealed record Judge0StatusPayload(
        [property: JsonPropertyName("id")] int Id,
        [property: JsonPropertyName("description")] string? Description);

    private sealed record Judge0LanguagePayload(
        [property: JsonPropertyName("id")] int Id,
        [property: JsonPropertyName("name")] string? Name);
}
