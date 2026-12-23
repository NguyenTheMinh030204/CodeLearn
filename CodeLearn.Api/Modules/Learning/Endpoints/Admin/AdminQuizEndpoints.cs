using CodeLearn.Learning.DTOs.Admin;
using CodeLearn.Learning.Services.Admin;

namespace CodeLearn.Api.Modules.Learning.Endpoints.Admin;

public static class AdminQuizEndpoints
{
    public static IEndpointRouteBuilder MapAdminQuizEndpoints(this IEndpointRouteBuilder app)
    {
        var adminGroup = app.MapGroup("/api/v1/admin")
            .WithTags("Admin - Quiz")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));

        adminGroup.MapGet("/lessons/{lessonId:guid}/quiz/questions", async (
            Guid lessonId,
            IAdminQuizService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetQuestionsAsync(lessonId, ct)))
            .Produces<IReadOnlyList<AdminQuizQuestionDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        adminGroup.MapPost("/lessons/{lessonId:guid}/quiz/questions", async (
            Guid lessonId,
            UpsertQuizQuestionRequest req,
            IAdminQuizService service,
            CancellationToken ct) =>
        {
            var created = await service.CreateQuestionAsync(lessonId, req, ct);
            return Results.Created($"/api/v1/admin/quiz-questions/{created.Id}", created);
        })
        .Produces<AdminQuizQuestionDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound);

        adminGroup.MapPut("/quiz-questions/{questionId:guid}", async (
            Guid questionId,
            UpsertQuizQuestionRequest req,
            IAdminQuizService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateQuestionAsync(questionId, req, ct)))
            .Produces<AdminQuizQuestionDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        adminGroup.MapDelete("/quiz-questions/{questionId:guid}", async (
            Guid questionId,
            IAdminQuizService service,
            CancellationToken ct) =>
        {
            await service.DeleteQuestionAsync(questionId, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }
}
