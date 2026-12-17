using System.Security.Claims;
using CodeLearn.Judge.DTOs.Contest;
using CodeLearn.Judge.Services.Contest;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Api.Modules.Judge.Endpoints;

public static class ContestEndpoints
{
    public static IEndpointRouteBuilder MapContestEndpoints(this IEndpointRouteBuilder app)
    {
        var clientGroup = app.MapGroup("/api/v1/contests")
            .WithTags("Client - Contests");

        clientGroup.MapGet("/", async (
            ClaimsPrincipal user,
            IContestService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetPublishedContestsAsync(TryGetUserId(user), ct)))
            .AllowAnonymous()
            .Produces<IReadOnlyList<ContestSummaryDto>>(StatusCodes.Status200OK);

        clientGroup.MapGet("/{id:guid}", async (
            ClaimsPrincipal user,
            Guid id,
            IContestService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetContestDetailAsync(id, TryGetUserId(user), ct)))
            .AllowAnonymous()
            .Produces<ContestSummaryDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        clientGroup.MapPost("/{id:guid}/register", async (
            ClaimsPrincipal user,
            Guid id,
            IContestService service,
            CancellationToken ct) =>
        {
            await service.RegisterAsync(GetRequiredUserId(user), id, ct);
            return Results.NoContent();
        })
        .RequireAuthorization()
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound);

        clientGroup.MapGet("/{id:guid}/standings", async (
            ClaimsPrincipal user,
            Guid id,
            IContestService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetStandingsAsync(id, TryGetUserId(user), ct)))
            .AllowAnonymous()
            .Produces<ContestStandingsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        var adminGroup = app.MapGroup("/api/v1/admin/contests")
            .WithTags("Admin - Contests")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));

        adminGroup.MapGet("/", async (IContestService service, CancellationToken ct) =>
            Results.Ok(await service.GetAdminContestsAsync(ct)))
            .Produces<IReadOnlyList<ContestSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        adminGroup.MapPost("/", async (
            ClaimsPrincipal user,
            UpsertContestRequest request,
            IContestService service,
            CancellationToken ct) =>
        {
            var created = await service.CreateContestAsync(GetRequiredUserId(user), request, ct);
            return Results.Created($"/api/v1/admin/contests/{created.Id}", created);
        })
        .Produces<ContestSummaryDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden);

        adminGroup.MapPut("/{id:guid}", async (
            Guid id,
            UpsertContestRequest request,
            IContestService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateContestAsync(id, request, ct)))
            .Produces<ContestSummaryDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        adminGroup.MapDelete("/{id:guid}", async (
            Guid id,
            IContestService service,
            CancellationToken ct) =>
        {
            await service.DeleteContestAsync(id, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        adminGroup.MapGet("/{id:guid}/participants", async (
            Guid id,
            string? search,
            IContestService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetAdminParticipantsAsync(id, search, ct)))
            .Produces<IReadOnlyList<AdminContestParticipantDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        adminGroup.MapDelete("/{id:guid}/participants/{userId:guid}", async (
            Guid id,
            Guid userId,
            IContestService service,
            CancellationToken ct) =>
        {
            await service.RemoveAdminParticipantAsync(id, userId, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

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
