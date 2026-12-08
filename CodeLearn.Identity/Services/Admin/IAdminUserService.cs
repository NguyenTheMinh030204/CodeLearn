using CodeLearn.Identity.DTOs.Admin;
using CodeLearn.Identity.DTOs.Client;
using CodeLearn.Shared.Models;

namespace CodeLearn.Identity.Services.Admin;

public interface IAdminUserService
{
    Task<PaginatedResult<UserDto>> GetUsersAsync(AdminUserFilterQuery query, CancellationToken ct = default);
    Task<UserDto> ToggleLockAsync(Guid userId, LockUserRequest request, CancellationToken ct = default);
}
