using System.Security.Claims;
using CodeLearn.Api.Modules.Notes.DTOs;
using CodeLearn.Api.Modules.Notes.Services;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Api.Modules.Notes.Endpoints.Client;

public static class LessonNoteEndpoints
{
    public static IEndpointRouteBuilder MapLessonNoteClientEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/notes")
            .WithTags("Client - Notes")
            .RequireAuthorization();

        group.MapGet("/", async (
            ClaimsPrincipal user,
            Guid? courseId,
            Guid? lessonId,
            string? search,
            int page,
            int pageSize,
            ILessonNoteService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetMyNotesAsync(
                GetRequiredUserId(user),
                courseId,
                lessonId,
                search,
                page <= 0 ? 1 : page,
                pageSize <= 0 ? 20 : pageSize,
                ct)))
            .Produces<PagedLessonNotesResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/lessons/{lessonId:guid}", async (
            ClaimsPrincipal user,
            Guid lessonId,
            ILessonNoteService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetLessonNotesAsync(GetRequiredUserId(user), lessonId, ct)))
            .Produces<IReadOnlyList<LessonNoteDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", async (
            ClaimsPrincipal user,
            CreateLessonNoteRequest request,
            ILessonNoteService service,
            CancellationToken ct) =>
        {
            var created = await service.CreateAsync(GetRequiredUserId(user), request, ct);
            return Results.Created($"/api/v1/notes/{created.Id}", created);
        })
        .Produces<LessonNoteDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{noteId:guid}", async (
            ClaimsPrincipal user,
            Guid noteId,
            UpdateLessonNoteRequest request,
            ILessonNoteService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateAsync(GetRequiredUserId(user), noteId, request, ct)))
            .Produces<LessonNoteDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{noteId:guid}", async (
            ClaimsPrincipal user,
            Guid noteId,
            ILessonNoteService service,
            CancellationToken ct) =>
        {
            await service.DeleteAsync(GetRequiredUserId(user), noteId, ct);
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
