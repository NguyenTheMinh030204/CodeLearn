using CodeLearn.Shared.Entities;

namespace CodeLearn.Identity.Entities;

public sealed class User : BaseEntity, IAuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string Role { get; set; } = "Client";
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? Gender { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public string? AvatarUrl { get; set; }
    public string? Bio { get; set; }
    public bool IsLocked { get; set; }
    public string? LockedReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
