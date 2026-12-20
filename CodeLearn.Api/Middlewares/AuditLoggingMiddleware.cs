using System.Diagnostics;
using System.Security.Claims;
using System.Text.Json;
using CodeLearn.Analytics.Entities;
using CodeLearn.Api.Modules.Audit.Interceptors;
using CodeLearn.Api.Modules.Audit.Services;
using Microsoft.AspNetCore.WebUtilities;

namespace CodeLearn.Api.Middlewares;

// Ghi nhật ký thao tác và sự kiện bảo mật ở tầng HTTP để không can thiệp vào logic các module cũ.
public sealed class AuditLoggingMiddleware(
    RequestDelegate next,
    IAuditLogQueue auditLogQueue,
    ILogger<AuditLoggingMiddleware> logger)
{
    private static readonly string[] SensitiveQueryKeyFragments =
    [
        "token",
        "password",
        "secret",
        "apikey",
        "api_key",
        "otp"
    ];

    private static readonly HashSet<string> MutatingMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        HttpMethods.Post,
        HttpMethods.Put,
        HttpMethods.Patch,
        HttpMethods.Delete
    };

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        try
        {
            await next(context);
        }
        finally
        {
            stopwatch.Stop();

            var statusCode = context.Response.StatusCode;
            var alreadyLoggedByEf = statusCode < StatusCodes.Status400BadRequest &&
                context.Items.ContainsKey(AuditSaveChangesInterceptor.HttpContextLoggedKey);

            var method = context.Request.Method;
            var shouldLog = !alreadyLoggedByEf && (
                MutatingMethods.Contains(method)
                || statusCode is StatusCodes.Status401Unauthorized
                    or StatusCodes.Status403Forbidden
                    or StatusCodes.Status429TooManyRequests
                || statusCode >= StatusCodes.Status500InternalServerError);

            if (shouldLog)
            {
                TryEnqueueAuditLog(context, method, path, statusCode, stopwatch.ElapsedMilliseconds);
            }
        }
    }

    private void TryEnqueueAuditLog(
        HttpContext context,
        string method,
        string path,
        int statusCode,
        long durationMs)
    {
        try
        {
            var userIdRaw = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            Guid? actorUserId = Guid.TryParse(userIdRaw, out var parsedId) ? parsedId : null;
            var actorEmail = context.User.FindFirstValue(ClaimTypes.Email);

            var (action, targetType, targetId) = ParseRouteMetadata(method, path);
            if (statusCode == StatusCodes.Status429TooManyRequests)
            {
                action = "RATE_LIMIT_EXCEEDED";
            }
            else if (statusCode >= StatusCodes.Status500InternalServerError)
            {
                action = $"{action}_ERROR";
            }

            var userAgent = context.Request.Headers.UserAgent.ToString();
            if (userAgent.Length > 256)
            {
                userAgent = userAgent[..256];
            }

            var details = new
            {
                queryString = SanitizeQueryString(context.Request.QueryString),
                userAgent = string.IsNullOrWhiteSpace(userAgent) ? null : userAgent
            };

            var statusText = statusCode < 400 ? "Success" : "Failed";
            var description = BuildDescription(action, targetType, statusCode);

            var entry = new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actorUserId,
                ActorEmail = actorEmail,
                Action = Truncate(action, 120),
                TargetType = targetType is null ? null : Truncate(targetType, 80),
                TargetId = targetId is null ? null : Truncate(targetId, 120),
                OldValue = "—",
                NewValue = description,
                HttpMethod = Truncate(method, 16),
                Path = Truncate(path, 512),
                StatusCode = statusCode,
                Status = statusText,
                DurationMs = durationMs,
                IpAddress = context.Connection.RemoteIpAddress?.ToString(),
                TraceId = context.TraceIdentifier,
                DetailsJson = JsonSerializer.Serialize(details),
                CreatedAt = DateTimeOffset.UtcNow
            };

            auditLogQueue.Enqueue(entry);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không thể đưa AuditLog vào hàng đợi nền cho {Method} {Path}", method, path);
        }
    }

    internal static string? SanitizeQueryString(QueryString queryString)
    {
        if (!queryString.HasValue || string.IsNullOrWhiteSpace(queryString.Value))
        {
            return null;
        }

        var parsed = QueryHelpers.ParseQuery(queryString.Value);
        var sanitized = new List<string>(parsed.Count);
        foreach (var kv in parsed)
        {
            var isSensitive = SensitiveQueryKeyFragments.Any(f =>
                kv.Key.Contains(f, StringComparison.OrdinalIgnoreCase));
            var value = isSensitive ? "[REDACTED]" : kv.Value.ToString();
            sanitized.Add($"{kv.Key}={value}");
        }

        return sanitized.Count > 0 ? "?" + string.Join('&', sanitized) : null;
    }

    private static (string Action, string? TargetType, string? TargetId) ParseRouteMetadata(string method, string path)
    {
        var segments = path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        // Bỏ tiền tố "api" và "v1" nếu có để tên Action gọn và dễ lọc.
        var startIndex = 0;
        if (segments.Length > 0 && segments[0].Equals("api", StringComparison.OrdinalIgnoreCase))
        {
            startIndex++;
        }
        if (segments.Length > startIndex && segments[startIndex].StartsWith("v", StringComparison.OrdinalIgnoreCase)
            && segments[startIndex].Length <= 3)
        {
            startIndex++;
        }

        var meaningful = segments[startIndex..];
        var actionParts = new List<string>();
        string? targetType = null;
        string? targetId = null;

        foreach (var seg in meaningful)
        {
            if (Guid.TryParse(seg, out _) || long.TryParse(seg, out _))
            {
                targetId ??= seg;
                continue;
            }

            var normalized = seg.Replace('-', '_').ToUpperInvariant();
            if (normalized is not ("ADMIN" or "CLIENT" or "LEARNING" or "IDENTITY"))
            {
                actionParts.Add(normalized);
            }

            if (seg is not ("admin" or "client" or "learning" or "identity" or "v1"))
            {
                targetType = NormalizeTargetType(seg);
            }
        }

        var verb = method.ToUpperInvariant() switch
        {
            "POST" => "CREATE",
            "PUT" => "UPDATE",
            "PATCH" => "PATCH",
            "DELETE" => "DELETE",
            _ => method.ToUpperInvariant()
        };

        var action = actionParts.Count > 0
            ? $"{string.Join('_', actionParts)}_{verb}"
            : $"API_{verb}";

        return (action, targetType, targetId);
    }

    private static string NormalizeTargetType(string segment)
    {
        var cleaned = segment.Replace('-', ' ');
        return cleaned.EndsWith("ies", StringComparison.OrdinalIgnoreCase)
            ? $"{char.ToUpperInvariant(cleaned[0])}{cleaned[1..^3]}y"
            : cleaned.EndsWith("s", StringComparison.OrdinalIgnoreCase) && cleaned.Length > 1
                ? $"{char.ToUpperInvariant(cleaned[0])}{cleaned[1..^1]}"
                : $"{char.ToUpperInvariant(cleaned[0])}{cleaned[1..]}";
    }

    private static string BuildDescription(string action, string? targetType, int statusCode)
    {
        var outcome = statusCode < 400 ? "Thành công" : "Thất bại";
        var target = string.IsNullOrWhiteSpace(targetType) ? "Hệ thống" : targetType;
        return action switch
        {
            "AUTH_LOGIN_CREATE" => $"Đăng nhập hệ thống ({outcome})",
            "AUTH_REGISTER_CREATE" => $"Đăng ký tài khoản mới ({outcome})",
            "AUTH_VERIFY_EMAIL_CREATE" => $"Xác thực email đăng ký ({outcome})",
            "AUTH_FORGOT_PASSWORD_CREATE" => $"Yêu cầu đặt lại mật khẩu ({outcome})",
            "AUTH_RESET_PASSWORD_CREATE" => $"Đặt lại mật khẩu ({outcome})",
            "AUTH_LOGOUT_CREATE" => $"Đăng xuất ({outcome})",
            "PROFILE_CHANGE_PASSWORD_CREATE" => $"Đổi mật khẩu tài khoản ({outcome})",
            "ADMIN_USERS_LOCK_PATCH" => $"Thay đổi trạng thái khóa tài khoản ({outcome})",
            "RATE_LIMIT_EXCEEDED" => "Vượt giới hạn tần suất yêu cầu",
            _ => $"Thao tác {target} ({outcome})"
        };
    }

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength];
}
