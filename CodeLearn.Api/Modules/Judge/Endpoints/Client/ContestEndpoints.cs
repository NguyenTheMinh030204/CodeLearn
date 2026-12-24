using System.Security.Claims;
using CodeLearn.Judge.DTOs.Contest;
using CodeLearn.Judge.Services.Contest;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Api.Modules.Judge.Endpoints.Client;

public static class ContestEndpoints
{
    public static IEndpointRouteBuilder MapContestClientEndpoints(this IEndpointRouteBuilder app)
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
            Results.Ok(await service.GetContestDetailAsync(id, GetRequiredUserId(user), ct)))
            .RequireAuthorization()
            .Produces<ContestSummaryDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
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
            Results.Ok(await service.GetStandingsAsync(id, GetRequiredUserId(user), ct)))
            .RequireAuthorization()
            .Produces<ContestStandingsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        clientGroup.MapGet("/{id:guid}/proctoring-status", async (
            ClaimsPrincipal user,
            Guid id,
            IContestService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetProctoringStatusAsync(id, GetRequiredUserId(user), ct)))
            .RequireAuthorization()
            .Produces<ContestProctoringStatusDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        clientGroup.MapPost("/{id:guid}/violations", async (
            ClaimsPrincipal user,
            Guid id,
            ReportContestViolationRequest request,
            IContestService service,
            CancellationToken ct) =>
            Results.Ok(await service.ReportViolationAsync(id, GetRequiredUserId(user), request, ct)))
            .RequireAuthorization()
            .Produces<ContestProctoringStatusDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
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
