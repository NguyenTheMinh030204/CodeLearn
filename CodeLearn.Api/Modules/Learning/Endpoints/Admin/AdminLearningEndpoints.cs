using System.Security.Claims;
using CodeLearn.Learning.DTOs.Admin;
using CodeLearn.Learning.Services.Admin;
using CodeLearn.Shared.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace CodeLearn.Api.Modules.Learning.Endpoints.Admin;

public static class AdminLearningEndpoints
{
    public static IEndpointRouteBuilder MapAdminLearningEndpoints(this IEndpointRouteBuilder app)
    {
        var adminGroup = app.MapGroup("/api/v1/admin")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));

        // 2.8. Quản trị Danh mục
        var categories = adminGroup.MapGroup("/categories").WithTags("Admin - Categories");

        categories.MapGet("/", async (IAdminLearningService service, CancellationToken ct) =>
            Results.Ok(await service.GetCategoriesAsync(ct)))
            .Produces<IReadOnlyList<AdminCategoryDto>>(StatusCodes.Status200OK);

        categories.MapPost("/", async (
            CreateCategoryRequest req,
            IAdminLearningService service,
            CancellationToken ct) =>
        {
            var created = await service.CreateCategoryAsync(req, ct);
            return Results.Created($"/api/v1/admin/categories/{created.Id}", created);
        })
        .Produces<AdminCategoryDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict);

        categories.MapPut("/{categoryId:guid}", async (
            Guid categoryId,
            UpdateCategoryRequest req,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateCategoryAsync(categoryId, req, ct)))
            .Produces<AdminCategoryDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        categories.MapDelete("/{categoryId:guid}", async (
            Guid categoryId,
            IAdminLearningService service,
            CancellationToken ct) =>
        {
            await service.DeleteCategoryAsync(categoryId, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        // 2.9. Quản trị Khóa học
        var courses = adminGroup.MapGroup("/courses").WithTags("Admin - Courses");

        courses.MapGet("/", async (
            [AsParameters] AdminCourseFilterQuery query,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetCoursesAsync(query, ct)))
            .Produces<IReadOnlyList<AdminCourseDto>>(StatusCodes.Status200OK);

        courses.MapPost("/", async (
            UpsertCourseRequest req,
            ClaimsPrincipal user,
            IAdminLearningService service,
            CancellationToken ct) =>
        {
            var created = await service.CreateCourseAsync(GetRequiredUserId(user), req, ct);
            return Results.Created($"/api/v1/admin/courses/{created.Id}", created);
        })
        .Produces<AdminCourseDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        courses.MapPut("/{courseId:guid}", async (
            Guid courseId,
            UpsertCourseRequest req,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateCourseAsync(courseId, req, ct)))
            .Produces<AdminCourseDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        courses.MapPatch("/{courseId:guid}/publish", async (
            Guid courseId,
            UpdatePublishStatusRequest req,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateCoursePublishAsync(courseId, req.IsPublished, ct)))
            .Produces<AdminCourseDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        courses.MapDelete("/{courseId:guid}", async (
            Guid courseId,
            IAdminLearningService service,
            CancellationToken ct) =>
        {
            await service.SoftDeleteCourseAsync(courseId, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound);

        courses.MapPatch("/{courseId:guid}/restore", async (
            Guid courseId,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.RestoreCourseAsync(courseId, ct)))
            .Produces<AdminCourseDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        courses.MapGet("/{courseId:guid}/enrollments", async (
            Guid courseId,
            [AsParameters] AdminCourseEnrollmentFilterQuery query,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetCourseEnrollmentsAsync(courseId, query, ct)))
            .Produces<IReadOnlyList<AdminCourseEnrollmentDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // 2.10. Quản trị Chương học
        var chapters = adminGroup.MapGroup("/chapters").WithTags("Admin - Chapters");

        chapters.MapGet("/", async (Guid? courseId, IAdminLearningService service, CancellationToken ct) =>
            Results.Ok(await service.GetChaptersAsync(courseId, ct)))
            .Produces<IReadOnlyList<AdminChapterDto>>(StatusCodes.Status200OK);

        chapters.MapPost("/", async (
            UpsertChapterRequest req,
            IAdminLearningService service,
            CancellationToken ct) =>
        {
            var created = await service.CreateChapterAsync(req, ct);
            return Results.Created($"/api/v1/admin/chapters/{created.Id}", created);
        })
        .Produces<AdminChapterDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        chapters.MapPut("/{chapterId:guid}", async (
            Guid chapterId,
            UpsertChapterRequest req,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateChapterAsync(chapterId, req, ct)))
            .Produces<AdminChapterDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        chapters.MapDelete("/{chapterId:guid}", async (
            Guid chapterId,
            IAdminLearningService service,
            CancellationToken ct) =>
        {
            await service.DeleteChapterAsync(chapterId, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        // 2.11 & 2.12. Quản trị Bài học & Đồng bộ RAG
        var lessons = adminGroup.MapGroup("/lessons").WithTags("Admin - Lessons");

        lessons.MapGet("/", async (Guid? chapterId, IAdminLearningService service, CancellationToken ct) =>
            Results.Ok(await service.GetLessonsAsync(chapterId, ct)))
            .Produces<IReadOnlyList<AdminLessonDto>>(StatusCodes.Status200OK);

        lessons.MapPost("/", async (
            UpsertLessonRequest req,
            IAdminLearningService service,
            CancellationToken ct) =>
        {
            var created = await service.CreateLessonAsync(req, ct);
            return Results.Created($"/api/v1/admin/lessons/{created.Id}", created);
        })
        .Produces<AdminLessonDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        lessons.MapPut("/{lessonId:guid}", async (
            Guid lessonId,
            UpsertLessonRequest req,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateLessonAsync(lessonId, req, ct)))
            .Produces<AdminLessonDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        lessons.MapPatch("/{lessonId:guid}/publish", async (
            Guid lessonId,
            UpdatePublishStatusRequest req,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateLessonPublishAsync(lessonId, req.IsPublished, ct)))
            .Produces<AdminLessonDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        lessons.MapDelete("/{lessonId:guid}", async (
            Guid lessonId,
            IAdminLearningService service,
            CancellationToken ct) =>
        {
            await service.DeleteLessonAsync(lessonId, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        lessons.MapPost("/{lessonId:guid}/embed", async (
            Guid lessonId,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.EmbedLessonAsync(lessonId, ct)))
            .Produces<LessonEmbedResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        // Tài liệu đính kèm trực thuộc Bài học
        lessons.MapGet("/resources", async (Guid? lessonId, IAdminLearningService service, CancellationToken ct) =>
            Results.Ok(await service.GetResourcesAsync(lessonId, ct)))
            .Produces<IReadOnlyList<AdminLearningResourceDto>>(StatusCodes.Status200OK);

        lessons.MapGet("/{lessonId:guid}/resources", async (
            Guid lessonId,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetResourcesAsync(lessonId, ct)))
            .Produces<IReadOnlyList<AdminLearningResourceDto>>(StatusCodes.Status200OK);

        lessons.MapPost("/{lessonId:guid}/resources", async (
            Guid lessonId,
            UpsertResourceRequest req,
            IAdminLearningService service,
            CancellationToken ct) =>
        {
            var created = await service.CreateResourceAsync(req with { LessonId = lessonId }, ct);
            return Results.Created($"/api/v1/admin/lessons/{lessonId}/resources/{created.Id}", created);
        })
        .Produces<AdminLearningResourceDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound);

        lessons.MapPut("/{lessonId:guid}/resources/{resourceId:guid}", async (
            Guid lessonId,
            Guid resourceId,
            UpsertResourceRequest req,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateResourceAsync(lessonId, resourceId, req with { LessonId = lessonId }, ct)))
            .Produces<AdminLearningResourceDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        lessons.MapDelete("/{lessonId:guid}/resources/{resourceId:guid}", async (
            Guid lessonId,
            Guid resourceId,
            IAdminLearningService service,
            CancellationToken ct) =>
        {
            await service.DeleteResourceAsync(lessonId, resourceId, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound);

        // 2.14. Tải ảnh thumbnail (Danh mục / Khóa học)
        var uploads = adminGroup.MapGroup("/uploads").WithTags("Admin - Uploads");

        uploads.MapPost("/thumbnail", async (
            IFormFile file,
            IAdminLearningService service,
            CancellationToken ct) =>
        {
            await using var stream = file.OpenReadStream();
            var result = await service.UploadThumbnailAsync(
                stream,
                file.FileName,
                file.ContentType,
                file.Length,
                ct);
            return Results.Ok(result);
        })
        .DisableAntiforgery()
        .WithMetadata(new RequestSizeLimitAttribute(6 * 1024 * 1024))
        .Produces<UploadThumbnailResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest);

        // 2.15. Quản trị Đánh giá khóa học
        var reviews = adminGroup.MapGroup("/reviews").WithTags("Admin - Reviews");

        reviews.MapGet("/", async (
            [AsParameters] AdminCourseReviewFilterQuery query,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetCourseReviewsAsync(query, ct)))
            .Produces<IReadOnlyList<AdminCourseReviewDto>>(StatusCodes.Status200OK);

        reviews.MapPut("/{reviewId:guid}/reply", async (
            Guid reviewId,
            AdminReplyReviewRequest req,
            ClaimsPrincipal user,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.ReplyCourseReviewAsync(GetRequiredUserId(user), reviewId, req, ct)))
            .Produces<AdminCourseReviewDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        reviews.MapDelete("/{reviewId:guid}", async (
            Guid reviewId,
            IAdminLearningService service,
            CancellationToken ct) =>
        {
            await service.DeleteCourseReviewAsync(reviewId, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound);

        // 2.16. Quản trị FAQ
        var faqs = adminGroup.MapGroup("/faqs").WithTags("Admin - FAQs");

        faqs.MapGet("/", async (IAdminLearningService service, CancellationToken ct) =>
            Results.Ok(await service.GetFaqsAsync(ct)))
            .Produces<IReadOnlyList<AdminFaqItemDto>>(StatusCodes.Status200OK);

        faqs.MapPost("/", async (
            UpsertFaqRequest req,
            IAdminLearningService service,
            CancellationToken ct) =>
        {
            var created = await service.CreateFaqAsync(req, ct);
            return Results.Created($"/api/v1/admin/faqs/{created.Id}", created);
        })
        .Produces<AdminFaqItemDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest);

        faqs.MapPut("/{faqId:guid}", async (
            Guid faqId,
            UpsertFaqRequest req,
            IAdminLearningService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateFaqAsync(faqId, req, ct)))
            .Produces<AdminFaqItemDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        faqs.MapDelete("/{faqId:guid}", async (
            Guid faqId,
            IAdminLearningService service,
            CancellationToken ct) =>
        {
            await service.DeleteFaqAsync(faqId, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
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
