namespace CodeLearn.Api.Modules.Audit.DTOs;

public sealed record AuditLogDto(
    Guid Id,
    Guid? ActorUserId,
    string? ActorFullName,
    string? ActorRole,
    string Action,
    string? EntityName,
    string? EntityId,
    string? OldValue,
    string? NewValue,
    DateTimeOffset CreatedAt);

public sealed class AuditLogFilterQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public string? Search { get; set; }
    public string? Action { get; set; }
    public string? ActorRole { get; set; }
    public string? EntityName { get; set; }
    public DateTimeOffset? FromDate { get; set; }
    public DateTimeOffset? ToDate { get; set; }
}
