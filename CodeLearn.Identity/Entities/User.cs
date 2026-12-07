using CodeLearn.Shared.Entities;

namespace CodeLearn.Identity.Entities;

// Map thẳng vào bảng users theo ERD 22 bảng, không dùng bộ bảng AspNet* mặc định để giữ CSDL gọn chuẩn 3NF.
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
    public bool IsEmailVerified { get; set; }
    public bool IsLocked { get; set; }
    public string? LockedReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
