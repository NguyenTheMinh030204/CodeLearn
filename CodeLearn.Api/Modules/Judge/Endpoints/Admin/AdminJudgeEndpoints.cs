using System.Security.Claims;
using CodeLearn.Judge.DTOs.Admin;
using CodeLearn.Judge.DTOs.Client;
using CodeLearn.Judge.Services.Admin;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Models;

namespace CodeLearn.Api.Modules.Judge.Endpoints.Admin;

public static class AdminJudgeEndpoints
{
    public static IEndpointRouteBuilder MapAdminJudgeEndpoints(this IEndpointRouteBuilder app)
    {
        var adminGroup = app.MapGroup("/api/v1/admin")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));

        // 3.9. Quản trị Bài tập lập trình
        var problems = adminGroup.MapGroup("/problems").WithTags("Admin - Problems");

        problems.MapGet("/", async (
            string? search,
            Guid? categoryId,
            string? difficulty,
            string? scope,
            IAdminJudgeService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetProblemsAsync(search, categoryId, difficulty, scope, ct)))
            .Produces<IReadOnlyList<AdminProblemDto>>(StatusCodes.Status200OK);

        problems.MapPost("/", async (
            UpsertProblemRequest req,
            ClaimsPrincipal user,
            IAdminJudgeService service,
            CancellationToken ct) =>
        {
            var created = await service.CreateProblemAsync(GetRequiredUserId(user), req, ct);
            return Results.Created($"/api/v1/admin/problems/{created.Id}", created);
        })
        .Produces<AdminProblemDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        problems.MapPut("/{problemId:guid}", async (
            Guid problemId,
            UpsertProblemRequest req,
            IAdminJudgeService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateProblemAsync(problemId, req, ct)))
            .Produces<AdminProblemDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        problems.MapPatch("/{problemId:guid}/publish", async (
            Guid problemId,
            UpdateProblemPublishRequest req,
            IAdminJudgeService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateProblemPublishAsync(problemId, req.IsPublished, ct)))
            .Produces<AdminProblemDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        problems.MapPost("/{problemId:guid}/clone", async (
            Guid problemId,
            CloneProblemRequest req,
            ClaimsPrincipal user,
            IAdminJudgeService service,
            CancellationToken ct) =>
        {
            var cloned = await service.CloneProblemAsync(GetRequiredUserId(user), problemId, req, ct);
            return Results.Created($"/api/v1/admin/problems/{cloned.Id}", cloned);
        })
        .Produces<AdminProblemDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound);

        problems.MapDelete("/{problemId:guid}", async (
            Guid problemId,
            IAdminJudgeService service,
            CancellationToken ct) =>
        {
            await service.DeleteProblemAsync(problemId, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        // 3.10. Quản trị Ngôn ngữ lập trình
        var languages = adminGroup.MapGroup("/languages").WithTags("Admin - Languages");

        languages.MapGet("/", async (IAdminJudgeService service, CancellationToken ct) =>
            Results.Ok(await service.GetLanguagesAsync(ct)))
            .Produces<IReadOnlyList<ProgrammingLanguageDto>>(StatusCodes.Status200OK);

        languages.MapGet("/judge0-catalog", async (IAdminJudgeService service, CancellationToken ct) =>
            Results.Ok(await service.GetJudge0LanguageCatalogAsync(ct)))
            .Produces<IReadOnlyList<Judge0CatalogLanguageDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        languages.MapPost("/", async (
            UpsertLanguageRequest req,
            IAdminJudgeService service,
            CancellationToken ct) =>
        {
            var created = await service.CreateLanguageAsync(req, ct);
            return Results.Created($"/api/v1/admin/languages/{created.Id}", created);
        })
        .Produces<ProgrammingLanguageDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict);

        languages.MapPut("/{languageId:guid}", async (
            Guid languageId,
            UpsertLanguageRequest req,
            IAdminJudgeService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateLanguageAsync(languageId, req, ct)))
            .Produces<ProgrammingLanguageDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        languages.MapPatch("/{languageId:guid}/active", async (
            Guid languageId,
            UpdateLanguageActiveRequest req,
            IAdminJudgeService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateLanguageActiveAsync(languageId, req.IsActive, ct)))
            .Produces<ProgrammingLanguageDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // 3.11. Quản trị Test Cases
        var testCases = adminGroup.MapGroup("/test-cases").WithTags("Admin - TestCases");

        testCases.MapGet("/", async (
            Guid? problemId,
            IAdminJudgeService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetTestCasesAsync(problemId, ct)))
            .Produces<IReadOnlyList<AdminTestCaseDto>>(StatusCodes.Status200OK);

        testCases.MapPost("/", async (
            UpsertTestCaseRequest req,
            IAdminJudgeService service,
            CancellationToken ct) =>
        {
            var created = await service.CreateTestCaseAsync(req, ct);
            return Results.Created($"/api/v1/admin/test-cases/{created.Id}", created);
        })
        .Produces<AdminTestCaseDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        testCases.MapPut("/{testCaseId:guid}", async (
            Guid testCaseId,
            UpsertTestCaseRequest req,
            IAdminJudgeService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateTestCaseAsync(testCaseId, req, ct)))
            .Produces<AdminTestCaseDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        testCases.MapDelete("/{testCaseId:guid}", async (
            Guid testCaseId,
            IAdminJudgeService service,
            CancellationToken ct) =>
        {
            await service.DeleteTestCaseAsync(testCaseId, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        // 3.12. Theo dõi bài nộp [Admin]
        var submissions = adminGroup.MapGroup("/submissions").WithTags("Admin - Submissions");

        submissions.MapGet("/", async (
            [AsParameters] AdminSubmissionFilterQuery query,
            IAdminJudgeService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetSubmissionsAsync(query, ct)))
            .Produces<PaginatedResult<AdminSubmissionListItemDto>>(StatusCodes.Status200OK);

        submissions.MapGet("/{submissionId:guid}", async (
            Guid submissionId,
            IAdminJudgeService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetSubmissionDetailAsync(submissionId, ct)))
            .Produces<AdminSubmissionDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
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
