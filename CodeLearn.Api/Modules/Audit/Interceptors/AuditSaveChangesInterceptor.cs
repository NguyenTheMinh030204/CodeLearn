using System.Security.Claims;
using CodeLearn.Analytics.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CodeLearn.Api.Modules.Audit.Interceptors;

// Tự động ghi lại giá trị trước/sau của entity khi SaveChanges mà không cần sửa code các service cũ.
public sealed class AuditSaveChangesInterceptor(IHttpContextAccessor httpContextAccessor)
    : SaveChangesInterceptor
{
    public const string HttpContextLoggedKey = "CodeLearn.AuditLoggedByEf";

    private static readonly HashSet<string> IgnoredEntities = new(StringComparer.Ordinal)
    {
        nameof(AuditLog),
        "LessonEmbedding",
        "Notification",
        "Submission",
        "SubmissionTestResult",
        "LessonProgress",
        "ProblemAttempt"
    };

    private static readonly HashSet<string> SensitiveProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "PasswordHash",
        "Password",
        "SecurityStamp",
        "Token",
        "AccessToken",
        "RefreshToken",
        "Secret",
        "SecretKey",
        "ApiKey",
        "OtpHash"
    };

    private static readonly HashSet<string> NoiseProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "UpdatedAt",
        "CreatedAt",
        "LastSyncedAt",
        "LastEmbeddedAt"
    };

    private static readonly string[] SummaryPropertyNames =
    [
        "FullName",
        "Title",
        "Name",
        "Code",
        "Slug",
        "IsPublished",
        "IsLocked"
    ];

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        AppendAuditEntries(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        AppendAuditEntries(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void AppendAuditEntries(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var entries = context.ChangeTracker.Entries()
            .Where(e =>
                e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted &&
                !IgnoredEntities.Contains(e.Metadata.ClrType.Name))
            .ToList();

        if (entries.Count == 0)
        {
            return;
        }

        var httpContext = httpContextAccessor.HttpContext;
        var userIdRaw = httpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
        Guid? actorUserId = Guid.TryParse(userIdRaw, out var parsedId) ? parsedId : null;
        var actorEmail = httpContext?.User.FindFirstValue(ClaimTypes.Email);
        var ipAddress = httpContext?.Connection.RemoteIpAddress?.ToString();
        var traceId = httpContext?.TraceIdentifier;
        var method = httpContext?.Request.Method ?? "SYSTEM";
        var path = httpContext?.Request.Path.Value ?? "/internal/ef";
        var statusCode = httpContext?.Response.StatusCode is > 0 ? httpContext.Response.StatusCode : 200;

        var auditLogs = new List<AuditLog>();

        foreach (var entry in entries)
        {
            var log = BuildAuditLog(entry, actorUserId, actorEmail, ipAddress, traceId, method, path, statusCode);
            if (log is not null)
            {
                auditLogs.Add(log);
            }
        }

        if (auditLogs.Count == 0)
        {
            return;
        }

        context.Set<AuditLog>().AddRange(auditLogs);
        if (httpContext is not null)
        {
            httpContext.Items[HttpContextLoggedKey] = true;
        }
    }

    private static AuditLog? BuildAuditLog(
        EntityEntry entry,
        Guid? actorUserId,
        string? actorEmail,
        string? ipAddress,
        string? traceId,
        string method,
        string path,
        int statusCode)
    {
        var entityName = entry.Metadata.ClrType.Name;
        var entityId = ExtractPrimaryKey(entry);

        string action;
        string oldValue;
        string newValue;

        switch (entry.State)
        {
            case EntityState.Modified:
                var changed = entry.Properties
                    .Where(p =>
                        p.IsModified &&
                        !SensitiveProperties.Contains(p.Metadata.Name) &&
                        !NoiseProperties.Contains(p.Metadata.Name) &&
                        !Equals(p.OriginalValue, p.CurrentValue))
                    .Select(p => new
                    {
                        Name = p.Metadata.Name,
                        Old = FormatValue(p.OriginalValue),
                        New = FormatValue(p.CurrentValue)
                    })
                    .ToList();

                if (changed.Count == 0)
                {
                    return null;
                }

                action = $"{entityName.ToUpperInvariant()}_UPDATE";
                oldValue = string.Join("; ", changed.Select(c => $"{c.Name}: {c.Old}"));
                newValue = string.Join("; ", changed.Select(c => $"{c.Name}: {c.New}"));
                break;

            case EntityState.Deleted:
                action = $"{entityName.ToUpperInvariant()}_DELETE";
                oldValue = BuildSummary(entry.OriginalValues);
                newValue = "Đã xóa bản ghi";
                break;

            case EntityState.Added:
                action = $"{entityName.ToUpperInvariant()}_CREATE";
                oldValue = "—";
                newValue = BuildSummary(entry.CurrentValues);
                break;

            default:
                return null;
        }

        return new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorUserId,
            ActorEmail = actorEmail,
            Action = Truncate(action, 120),
            TargetType = Truncate(entityName, 80),
            TargetId = entityId is null ? null : Truncate(entityId, 120),
            OldValue = oldValue,
            NewValue = newValue,
            HttpMethod = Truncate(method, 16),
            Path = Truncate(path, 512),
            StatusCode = statusCode,
            Status = statusCode < 400 ? "Success" : "Failed",
            DurationMs = 0,
            IpAddress = ipAddress,
            TraceId = traceId,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }

    private static string? ExtractPrimaryKey(EntityEntry entry)
    {
        var pkProps = entry.Properties.Where(p => p.Metadata.IsPrimaryKey()).ToList();
        if (pkProps.Count == 0)
        {
            return null;
        }
        return string.Join(",", pkProps.Select(p => p.CurrentValue?.ToString() ?? p.OriginalValue?.ToString() ?? string.Empty));
    }

    private static string BuildSummary(PropertyValues values)
    {
        var parts = new List<string>();
        foreach (var propName in SummaryPropertyNames)
        {
            var prop = values.Properties.FirstOrDefault(p => p.Name == propName);
            if (prop is null) continue;
            var val = values[prop];
            if (val is null) continue;
            parts.Add($"{propName}: {FormatValue(val)}");
        }
        return parts.Count > 0 ? string.Join("; ", parts) : "—";
    }

    private static string FormatValue(object? value)
    {
        if (value is null) return "null";
        if (value is bool b) return b ? "Có" : "Không";
        var str = value.ToString() ?? string.Empty;
        return str.Length <= 80 ? str : $"{str[..77]}...";
    }

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength];
}
