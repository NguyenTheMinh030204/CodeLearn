using System.Security.Claims;
using CodeLearn.Learning.DTOs;
using CodeLearn.Learning.Services.Roadmap;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Api.Modules.Learning.Endpoints;

public static class RoadmapEndpoints
{
    public static IEndpointRouteBuilder MapRoadmapEndpoints(this IEndpointRouteBuilder app)
    {
        var clientGroup = app.MapGroup("/api/v1/roadmaps")
            .WithTags("Client - Roadmaps");

        clientGroup.MapGet("/", async (
            ClaimsPrincipal user,
            IRoadmapService roadmapService,
            CancellationToken ct) =>
            Results.Ok(await roadmapService.GetPublishedRoadmapsAsync(TryGetUserId(user), ct)))
            .AllowAnonymous()
            .Produces<IReadOnlyList<RoadmapDto>>(StatusCodes.Status200OK);

        var adminGroup = app.MapGroup("/api/v1/admin/roadmaps")
            .WithTags("Admin - Roadmaps")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));

        adminGroup.MapGet("/", async (IRoadmapService roadmapService, CancellationToken ct) =>
            Results.Ok(await roadmapService.GetAdminRoadmapsAsync(ct)))
            .Produces<IReadOnlyList<RoadmapDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        adminGroup.MapPost("/", async (
            ClaimsPrincipal user,
            UpsertRoadmapRequest request,
            IRoadmapService roadmapService,
            CancellationToken ct) =>
        {
            var created = await roadmapService.CreateRoadmapAsync(GetRequiredUserId(user), request, ct);
            return Results.Created($"/api/v1/admin/roadmaps/{created.Id}", created);
        })
        .Produces<RoadmapDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden);

        adminGroup.MapPut("/{id:guid}", async (
            Guid id,
            UpsertRoadmapRequest request,
            IRoadmapService roadmapService,
            CancellationToken ct) =>
            Results.Ok(await roadmapService.UpdateRoadmapAsync(id, request, ct)))
            .Produces<RoadmapDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        adminGroup.MapDelete("/{id:guid}", async (
            Guid id,
            IRoadmapService roadmapService,
            CancellationToken ct) =>
        {
            await roadmapService.DeleteRoadmapAsync(id, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static Guid? TryGetUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static Guid GetRequiredUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id)
            ? id
            : throw new UnauthorizedException("Token không hợp lệ.", "UNAUTHORIZED");
    }
}
