namespace CodeLearn.Identity.DTOs.Admin;

public sealed record AdminUserFilterQuery(
    string? Search,
    string? Role,
    bool? IsLocked,
    int Page = 1,
    int PageSize = 20);

public sealed record LockUserRequest(bool IsLocked, string? LockedReason);
