using System.Security.Claims;
using CodeLearn.Judge.DTOs.Client;
using CodeLearn.Judge.Services;
using CodeLearn.Judge.Services.Client;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Models;

namespace CodeLearn.Api.Modules.Judge.Endpoints.Client;

public static class JudgeEndpoints
{
    public static IEndpointRouteBuilder MapJudgeClientEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/languages", async (IJudgeService judgeService, CancellationToken ct) =>
            Results.Ok(await judgeService.GetActiveLanguagesAsync(ct)))
            .WithTags("Client - Judge")
            .Produces<IReadOnlyList<ProgrammingLanguageDto>>(StatusCodes.Status200OK);

        app.MapGet("/api/v1/problem-types", () => Results.Ok(ProblemTypeCatalog.All))
            .WithTags("Client - Judge")
            .Produces<IReadOnlyList<ProblemTypeMetaDto>>(StatusCodes.Status200OK);

        var problems = app.MapGroup("/api/v1/problems")
            .WithTags("Client - Judge");

        problems.MapGet("/", async (
            [AsParameters] ProblemFilterQuery query,
            ClaimsPrincipal user,
            IJudgeService judgeService,
            CancellationToken ct) =>
            Results.Ok(await judgeService.GetProblemsAsync(query, TryGetUserId(user), ct)))
            .Produces<PaginatedResult<ProblemListItemDto>>(StatusCodes.Status200OK);

        problems.MapGet("/{idOrSlug}", async (
            string idOrSlug,
            ClaimsPrincipal user,
            IJudgeService judgeService,
            CancellationToken ct) =>
            Results.Ok(await judgeService.GetProblemDetailAsync(idOrSlug, TryGetUserId(user), ct)))
            .Produces<ProblemDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        problems.MapPost("/{problemId:guid}/start", async (
            Guid problemId,
            ClaimsPrincipal user,
            IJudgeService judgeService,
            CancellationToken ct) =>
            Results.Ok(await judgeService.StartProblemAttemptAsync(GetRequiredUserId(user), problemId, ct)))
            .RequireAuthorization()
            .Produces<ProblemAttemptDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        var judge = app.MapGroup("/api/v1/judge")
            .WithTags("Client - Judge")
            .RequireAuthorization();

        judge.MapPost("/run", async (
            RunCodeRequest req,
            ClaimsPrincipal user,
            IJudgeService judgeService,
            CancellationToken ct) =>
            Results.Ok(await judgeService.RunCodeAsync(GetRequiredUserId(user), req, ct)))
            .RequireRateLimiting("judge-run")
            .Produces<RunCodeResultDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        judge.MapPost("/submit", async (
            SubmitCodeRequest req,
            HttpContext httpContext,
            ClaimsPrincipal user,
            IJudgeService judgeService,
            CancellationToken ct) =>
        {
            var idempotencyKey = httpContext.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await judgeService.SubmitCodeAsync(GetRequiredUserId(user), req, idempotencyKey, ct);
            return Results.Accepted($"/api/v1/submissions/{result.SubmissionId}", result);
        })
        .RequireRateLimiting("judge-submit")
        .Produces<SubmitCodeResponseDto>(StatusCodes.Status202Accepted)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

        var submissions = app.MapGroup("/api/v1/submissions")
            .WithTags("Client - Judge")
            .RequireAuthorization();

        submissions.MapGet("/", async (
            [AsParameters] SubmissionFilterQuery query,
            ClaimsPrincipal user,
            IJudgeService judgeService,
            CancellationToken ct) =>
            Results.Ok(await judgeService.GetSubmissionsAsync(GetRequiredUserId(user), query, ct)))
            .Produces<PaginatedResult<SubmissionListItemDto>>(StatusCodes.Status200OK);

        submissions.MapGet("/{submissionId:guid}", async (
            Guid submissionId,
            ClaimsPrincipal user,
            IJudgeService judgeService,
            CancellationToken ct) =>
            Results.Ok(await judgeService.GetSubmissionDetailAsync(
                submissionId,
                GetRequiredUserId(user),
                user.IsInRole("Admin"),
                ct)))
            .Produces<SubmissionDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static Guid? TryGetUserId(ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static Guid GetRequiredUserId(ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(raw, out var id))
        {
            throw new UnauthorizedException("Token không chứa định danh người dùng hợp lệ.");
        }
        return id;
    }
}
