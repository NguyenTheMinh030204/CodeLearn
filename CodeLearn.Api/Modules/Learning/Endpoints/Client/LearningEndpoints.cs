using System.Security.Claims;
using CodeLearn.Learning.DTOs.Client;
using CodeLearn.Learning.Services.Client;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Models;

namespace CodeLearn.Api.Modules.Learning.Endpoints.Client;

public static class LearningEndpoints
{
    public static IEndpointRouteBuilder MapLearningClientEndpoints(this IEndpointRouteBuilder app)
    {
        var categoriesGroup = app.MapGroup("/api/v1/categories")
            .WithTags("Client - Learning");

        categoriesGroup.MapGet("/", async (ILearningService learningService, CancellationToken ct) =>
            Results.Ok(await learningService.GetCategoriesAsync(ct)))
            .Produces<IReadOnlyList<CategoryDto>>(StatusCodes.Status200OK);

        app.MapGet("/api/v1/featured-videos", async (
            int? limit,
            ILearningService learningService,
            CancellationToken ct) =>
            Results.Ok(await learningService.GetFeaturedVideosAsync(limit ?? 8, ct)))
            .WithTags("Client - Learning")
            .Produces<IReadOnlyList<FeaturedVideoDto>>(StatusCodes.Status200OK);

        app.MapGet("/api/v1/faqs", async (
            ILearningService learningService,
            CancellationToken ct) =>
            Results.Ok(await learningService.GetFaqsAsync(ct)))
            .WithTags("Client - FAQ")
            .Produces<IReadOnlyList<FaqItemDto>>(StatusCodes.Status200OK);

        var coursesGroup = app.MapGroup("/api/v1/courses")
            .WithTags("Client - Learning");

        coursesGroup.MapGet("/", async (
            [AsParameters] CourseFilterQuery query,
            ClaimsPrincipal user,
            ILearningService learningService,
            CancellationToken ct) =>
            Results.Ok(await learningService.GetCoursesAsync(query, TryGetUserId(user), ct)))
            .Produces<PaginatedResult<CourseListItemDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        coursesGroup.MapGet("/{idOrSlug}", async (
            string idOrSlug,
            ClaimsPrincipal user,
            ILearningService learningService,
            CancellationToken ct) =>
            Results.Ok(await learningService.GetCourseDetailAsync(idOrSlug, TryGetUserId(user), ct)))
            .Produces<CourseDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        coursesGroup.MapPost("/{courseId:guid}/enroll", async (
            Guid courseId,
            ClaimsPrincipal user,
            ILearningService learningService,
            CancellationToken ct) =>
        {
            var result = await learningService.EnrollCourseAsync(GetRequiredUserId(user), courseId, ct);
            return Results.Created($"/api/v1/courses/{courseId}/progress", result);
        })
        .RequireAuthorization()
        .Produces<EnrollmentDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        coursesGroup.MapGet("/{courseId:guid}/progress", async (
            Guid courseId,
            ClaimsPrincipal user,
            ILearningService learningService,
            CancellationToken ct) =>
            Results.Ok(await learningService.GetCourseProgressAsync(GetRequiredUserId(user), IsAdmin(user), courseId, ct)))
            .RequireAuthorization()
            .Produces<CourseProgressDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        coursesGroup.MapGet("/{courseId:guid}/reviews", async (
            Guid courseId,
            ClaimsPrincipal user,
            ILearningService learningService,
            CancellationToken ct) =>
            Results.Ok(await learningService.GetCourseReviewsAsync(courseId, TryGetUserId(user), ct)))
            .Produces<CourseReviewsResponseDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        coursesGroup.MapPut("/{courseId:guid}/reviews", async (
            Guid courseId,
            UpsertCourseReviewRequest req,
            ClaimsPrincipal user,
            ILearningService learningService,
            CancellationToken ct) =>
            Results.Ok(await learningService.UpsertCourseReviewAsync(GetRequiredUserId(user), courseId, req, ct)))
            .RequireAuthorization()
            .Produces<CourseReviewDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        var lessonsGroup = app.MapGroup("/api/v1/lessons")
            .WithTags("Client - Learning")
            .RequireAuthorization();

        lessonsGroup.MapGet("/{lessonId:guid}", async (
            Guid lessonId,
            ClaimsPrincipal user,
            ILearningService learningService,
            CancellationToken ct) =>
            Results.Ok(await learningService.GetLessonDetailAsync(GetRequiredUserId(user), IsAdmin(user), lessonId, ct)))
            .Produces<LessonDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        lessonsGroup.MapPost("/{lessonId:guid}/heartbeat", async (
            Guid lessonId,
            LessonHeartbeatRequest? req,
            ClaimsPrincipal user,
            ILearningService learningService,
            CancellationToken ct) =>
            Results.Ok(await learningService.RecordLessonHeartbeatAsync(
                GetRequiredUserId(user),
                IsAdmin(user),
                lessonId,
                req ?? new LessonHeartbeatRequest(),
                ct)))
            .Produces<LessonHeartbeatDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        lessonsGroup.MapPut("/{lessonId:guid}/progress", async (
            Guid lessonId,
            UpdateLessonProgressRequest req,
            ClaimsPrincipal user,
            ILearningService learningService,
            CancellationToken ct) =>
            Results.Ok(await learningService.UpdateLessonProgressAsync(GetRequiredUserId(user), IsAdmin(user), lessonId, req, ct)))
            .Produces<LessonProgressDto>(StatusCodes.Status200OK)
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
        return TryGetUserId(principal)
            ?? throw new UnauthorizedException("Token không hợp lệ.", "UNAUTHORIZED");
    }

    private static bool IsAdmin(ClaimsPrincipal principal)
        => principal.IsInRole("Admin");
}
