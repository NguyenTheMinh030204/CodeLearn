using CodeLearn.Identity.Data;
using CodeLearn.Identity.DTOs.Admin;
using CodeLearn.Identity.DTOs.Client;
using CodeLearn.Identity.Services.Client;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Models;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Identity.Services.Admin;

public sealed class AdminUserService(
    IIdentityDbContext db,
    ITokenService tokenService) : IAdminUserService
{
    public async Task<PaginatedResult<UserDto>> GetUsersAsync(AdminUserFilterQuery query, CancellationToken ct = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var usersQuery = db.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            usersQuery = usersQuery.Where(u =>
                u.FullName.ToLower().Contains(term) ||
                u.Email.ToLower().Contains(term) ||
                u.Code.ToLower().Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            var role = query.Role.Trim().ToLowerInvariant();
            usersQuery = usersQuery.Where(u => u.Role.ToLower() == role);
        }

        if (query.IsLocked.HasValue)
        {
            usersQuery = usersQuery.Where(u => u.IsLocked == query.IsLocked.Value);
        }

        var total = await usersQuery.CountAsync(ct);
        var items = await usersQuery
            .OrderByDescending(u => u.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => u.ToDto())
            .ToListAsync(ct);

        return PaginatedResult<UserDto>.Create(items, total, page, pageSize);
    }

    public async Task<UserDto> ToggleLockAsync(Guid userId, LockUserRequest request, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy người dùng.", "USER_NOT_FOUND");

        if (string.Equals(user.Role, "Admin", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException("Không thể khóa tài khoản quản trị viên.", 400, "CANNOT_LOCK_ADMIN");
        }

        user.IsLocked = request.IsLocked;
        user.LockedReason = request.IsLocked
            ? (string.IsNullOrWhiteSpace(request.LockedReason) ? "Bị quản trị viên khóa tài khoản." : request.LockedReason.Trim())
            : null;

        await db.SaveChangesAsync(ct);

        if (user.IsLocked)
        {
            // Thu hồi toàn bộ session và refresh token trên Redis để tài khoản bị khóa mất hiệu lực tức thì (BR-02).
            await tokenService.RevokeSessionAsync(user.Id);
        }

        return user.ToDto();
    }
}
