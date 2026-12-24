using System.Security.Claims;
using CodeLearn.Judge.DTOs.Contest;
using CodeLearn.Judge.Services.Contest;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Api.Modules.Judge.Endpoints.Admin;

public static class AdminContestEndpoints
{
    public static IEndpointRouteBuilder MapAdminContestEndpoints(this IEndpointRouteBuilder app)
    {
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

        adminGroup.MapGet("/{id:guid}/proctoring", async (
            Guid id,
            IContestService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetAdminProctoringAsync(id, ct)))
            .Produces<AdminContestProctoringDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        adminGroup.MapGet("/{id:guid}/participants/{userId:guid}/violations", async (
            Guid id,
            Guid userId,
            IContestService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetAdminParticipantViolationsAsync(id, userId, ct)))
            .Produces<IReadOnlyList<AdminContestViolationLogDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        adminGroup.MapPost("/{id:guid}/participants/{userId:guid}/unlock", async (
            ClaimsPrincipal user,
            Guid id,
            Guid userId,
            UnlockContestParticipantRequest? request,
            IContestService service,
            CancellationToken ct) =>
        {
            await service.UnlockParticipantAsync(
                id,
                userId,
                GetRequiredUserId(user),
                request?.ResetViolationCount ?? true,
                ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound);

        adminGroup.MapPost("/{id:guid}/participants/{userId:guid}/lock", async (
            Guid id,
            Guid userId,
            LockContestParticipantRequest? request,
            IContestService service,
            CancellationToken ct) =>
        {
            await service.LockParticipantAsync(id, userId, request?.Reason, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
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
