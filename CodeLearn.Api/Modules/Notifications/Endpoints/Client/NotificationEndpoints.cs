using System.Security.Claims;
using CodeLearn.Api.Modules.Notifications.DTOs;
using CodeLearn.Api.Modules.Notifications.Services;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Api.Modules.Notifications.Endpoints.Client;

public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationClientEndpoints(this IEndpointRouteBuilder app)
    {
        var clientGroup = app.MapGroup("/api/v1/notifications")
            .WithTags("Client - Notifications")
            .RequireAuthorization();

        clientGroup.MapGet("/", async (
            ClaimsPrincipal user,
            [AsParameters] NotificationFilterQuery query,
            INotificationService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetMyNotificationsAsync(GetUserId(user), query, ct)))
            .Produces<NotificationListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        clientGroup.MapGet("/unread-count", async (
            ClaimsPrincipal user,
            INotificationService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetUnreadCountAsync(GetUserId(user), ct)))
            .Produces<UnreadCountResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        clientGroup.MapPatch("/{id:guid}/read", async (
            ClaimsPrincipal user,
            Guid id,
            INotificationService service,
            CancellationToken ct) =>
        {
            await service.MarkAsReadAsync(GetUserId(user), id, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

        clientGroup.MapPatch("/{id:guid}/unread", async (
            ClaimsPrincipal user,
            Guid id,
            INotificationService service,
            CancellationToken ct) =>
        {
            await service.MarkAsUnreadAsync(GetUserId(user), id, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

        clientGroup.MapPatch("/read-all", async (
            ClaimsPrincipal user,
            INotificationService service,
            CancellationToken ct) =>
        {
            await service.MarkAllAsReadAsync(GetUserId(user), ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        clientGroup.MapDelete("/{id:guid}", async (
            ClaimsPrincipal user,
            Guid id,
            INotificationService service,
            CancellationToken ct) =>
        {
            await service.DeleteAsync(GetUserId(user), id, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static Guid GetUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id)
            ? id
            : throw new UnauthorizedException("Token không hợp lệ.", "UNAUTHORIZED");
    }
}
