using CodeLearn.Identity.DTOs.Admin;
using CodeLearn.Identity.DTOs.Client;
using CodeLearn.Identity.Services.Admin;
using CodeLearn.Shared.Models;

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
            CancellationToken ct) =>
            Results.Ok(await adminUserService.ToggleLockAsync(userId, req, ct)))
            .Produces<UserDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }
}
