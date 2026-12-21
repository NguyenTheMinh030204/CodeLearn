using CodeLearn.Api.Modules.Notifications.DTOs;
using CodeLearn.Api.Modules.Notifications.Services;
using CodeLearn.Shared.Models;

namespace CodeLearn.Api.Modules.Notifications.Endpoints.Admin;

public static class AdminNotificationEndpoints
{
    public static IEndpointRouteBuilder MapAdminNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var adminGroup = app.MapGroup("/api/v1/admin/notifications")
            .WithTags("Admin - Notifications")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));

        adminGroup.MapGet("/", async (
            [AsParameters] AdminNotificationFilterQuery query,
            INotificationService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetAdminNotificationsAsync(query, ct)))
            .Produces<PaginatedResult<AdminNotificationItemDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        adminGroup.MapPost("/broadcast", async (
            AdminBroadcastNotificationRequest req,
            INotificationService service,
            CancellationToken ct) =>
            Results.Ok(await service.BroadcastAsync(req, ct)))
            .Produces<AdminBroadcastNotificationResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        adminGroup.MapDelete("/{id:guid}", async (
            Guid id,
            INotificationService service,
            CancellationToken ct) =>
        {
            await service.DeleteAdminNotificationAsync(id, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }
}
