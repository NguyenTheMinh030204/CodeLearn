using CodeLearn.Identity.DTOs.Client;
using CodeLearn.Identity.Entities;

namespace CodeLearn.Identity.Services.Client;

internal static class UserMappings
{
    public static UserDto ToDto(this User user) => new(
        user.Id,
        user.Code,
        user.Role,
        user.Email,
        user.FullName,
        user.PhoneNumber,
        user.Gender,
        user.DateOfBirth,
        user.AvatarUrl,
        user.Bio,
        user.IsLocked,
        user.LockedReason,
        user.CreatedAt,
        user.UpdatedAt);
}
