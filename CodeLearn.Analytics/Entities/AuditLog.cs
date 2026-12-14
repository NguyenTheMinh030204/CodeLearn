using CodeLearn.Shared.Entities;

namespace CodeLearn.Analytics.Entities;

public class AuditLog : BaseEntity
{
    public Guid? ActorUserId { get; set; }
    public string? ActorEmail { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? TargetType { get; set; }
    public string? TargetId { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string HttpMethod { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public int StatusCode { get; set; }
    public string Status { get; set; } = string.Empty;
    public long DurationMs { get; set; }
    public string? IpAddress { get; set; }
    public string? TraceId { get; set; }
    public string? DetailsJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
