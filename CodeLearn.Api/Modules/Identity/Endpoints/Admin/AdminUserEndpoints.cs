using CodeLearn.Api.Modules.Notifications.Hubs;
using CodeLearn.Identity.DTOs.Admin;
using CodeLearn.Identity.DTOs.Client;
using CodeLearn.Identity.Services.Admin;
using CodeLearn.Shared.Models;
using CodeLearn.Shared.Presence;
using Microsoft.AspNetCore.SignalR;

namespace CodeLearn.Api.Modules.Identity.Endpoints.Admin;

public static class AdminUserEndpoints
{
    public static IEndpointRouteBuilder MapAdminUserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/users")
            .WithTags("Admin - Users")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));

        group.MapGet("/", async (
            [AsParameters] AdminUserFilterQuery query,
            IAdminUserService adminUserService,
            CancellationToken ct) =>
            Results.Ok(await adminUserService.GetUsersAsync(query, ct)))
            .Produces<PaginatedResult<UserDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPatch("/{userId:guid}/lock", async (
            Guid userId,
            LockUserRequest req,
            IAdminUserService adminUserService,
            IHubContext<NotificationHub> hubContext,
            CancellationToken ct) =>
        {
            var updated = await adminUserService.ToggleLockAsync(userId, req, ct);
            await hubContext.Clients.Group(NotificationHub.AdminGroupName).SendAsync(
                "UserLockChanged",
                new { userId, isLocked = updated.IsLocked, lockedReason = updated.LockedReason },
                ct);

            if (updated.IsLocked)
            {
                await hubContext.Clients.Group(NotificationHub.GetUserGroupName(userId)).SendAsync(
                    "AccountLocked",
                    new { reason = updated.LockedReason },
                    ct);
            }

            return Results.Ok(updated);
        })
            .Produces<UserDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/presence", async (
            string? userIds,
            IUserPresenceService presenceService,
            CancellationToken ct) =>
        {
            var parsedIds = (userIds ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(raw => Guid.TryParse(raw, out var g) ? g : Guid.Empty)
                .Where(g => g != Guid.Empty)
                .Distinct()
                .Take(200)
                .ToList();

            var map = await presenceService.GetPresenceAsync(parsedIds, ct);
            var onlineCount = await presenceService.GetOnlineCountAsync(ct);

            return Results.Ok(new
            {
                onlineCount,
                users = map.ToDictionary(
                    kv => kv.Key.ToString(),
                    kv => new { isOnline = kv.Value.IsOnline, lastActiveAt = kv.Value.LastActiveAt })
            });
        })
        .Produces(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden);

        return app;
    }
}
