namespace CodeLearn.Identity.DTOs.Client;

public sealed record UserDto(
    Guid Id,
    string Code,
    string Role,
    string Email,
    string FullName,
    string? PhoneNumber,
    string? Gender,
    DateOnly? DateOfBirth,
    string? AvatarUrl,
    string? Bio,
    bool IsLocked,
    string? LockedReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record UpdateProfileRequest(
    string FullName,
    string? PhoneNumber,
    string? Gender,
    DateOnly? DateOfBirth,
    string? Bio,
    string? AvatarUrl);

public sealed record UploadAvatarResponse(string AvatarUrl);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
