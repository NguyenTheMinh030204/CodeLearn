using System.Security.Claims;
using CodeLearn.Api.Modules.Bookmarks.DTOs;
using CodeLearn.Api.Modules.Bookmarks.Services;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Api.Modules.Bookmarks.Endpoints.Client;

public static class BookmarkEndpoints
{
    public static IEndpointRouteBuilder MapBookmarkClientEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/bookmarks")
            .WithTags("Client - Bookmarks")
            .RequireAuthorization();

        group.MapGet("/", async (
            ClaimsPrincipal user,
            string? targetType,
            IBookmarkService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetMyBookmarksAsync(GetRequiredUserId(user), targetType, ct)))
            .Produces<IReadOnlyList<BookmarkItemDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/check", async (
            ClaimsPrincipal user,
            string targetType,
            Guid targetId,
            IBookmarkService service,
            CancellationToken ct) =>
            Results.Ok(await service.CheckAsync(GetRequiredUserId(user), targetType, targetId, ct)))
            .Produces<ToggleBookmarkResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/toggle", async (
            ClaimsPrincipal user,
            ToggleBookmarkRequest request,
            IBookmarkService service,
            CancellationToken ct) =>
            Results.Ok(await service.ToggleAsync(GetRequiredUserId(user), request, ct)))
            .Produces<ToggleBookmarkResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static Guid GetRequiredUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id)
            ? id
            : throw new UnauthorizedException("Token không hợp lệ.", "UNAUTHORIZED");
    }
}
