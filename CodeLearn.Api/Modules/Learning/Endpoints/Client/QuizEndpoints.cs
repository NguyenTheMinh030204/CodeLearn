using System.Security.Claims;
using CodeLearn.Learning.DTOs.Client;
using CodeLearn.Learning.Services.Client;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Api.Modules.Learning.Endpoints.Client;

public static class QuizEndpoints
{
    public static IEndpointRouteBuilder MapQuizClientEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/lessons/{lessonId:guid}/quiz")
            .WithTags("Client - Quiz")
            .RequireAuthorization();

        group.MapGet("/", async (
            Guid lessonId,
            ClaimsPrincipal user,
            IQuizService quizService,
            CancellationToken ct) =>
            Results.Ok(await quizService.GetQuizStateAsync(GetRequiredUserId(user), IsAdmin(user), lessonId, ct)))
            .Produces<QuizStateDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/submit", async (
            Guid lessonId,
            SubmitQuizRequest req,
            ClaimsPrincipal user,
            IQuizService quizService,
            CancellationToken ct) =>
            Results.Ok(await quizService.SubmitQuizAsync(GetRequiredUserId(user), IsAdmin(user), lessonId, req, ct)))
            .Produces<SubmitQuizResultDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static Guid GetRequiredUserId(ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        return Guid.TryParse(raw, out var userId)
            ? userId
            : throw new UnauthorizedException("Phiên đăng nhập không hợp lệ.", "UNAUTHORIZED");
    }

    private static bool IsAdmin(ClaimsPrincipal user) => user.IsInRole("Admin");
}
