using CodeLearn.Analytics.DTOs.Admin;
using CodeLearn.Analytics.Services.Admin;
using Microsoft.AspNetCore.Mvc;

namespace CodeLearn.Api.Modules.Analytics.Endpoints.Admin;

public static class AdminAnalyticsEndpoints
{
    public static IEndpointRouteBuilder MapAdminAnalyticsEndpoints(this IEndpointRouteBuilder app)
    {
        var adminGroup = app.MapGroup("/api/v1/admin")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));

        adminGroup.MapGet("/dashboard", async (IAdminAnalyticsService service, CancellationToken ct) =>
            Results.Ok(await service.GetDashboardAsync(ct)))
            .WithTags("Admin - Dashboard")
            .Produces<AdminDashboardDto>(StatusCodes.Status200OK);

        var badges = adminGroup.MapGroup("/badges").WithTags("Admin - Badges");

        badges.MapGet("/", async (IAdminAnalyticsService service, CancellationToken ct) =>
            Results.Ok(await service.GetBadgesAsync(ct)))
            .Produces<IReadOnlyList<AdminBadgeDto>>(StatusCodes.Status200OK);

        badges.MapPost("/", async (
            UpsertBadgeRequest req,
            IAdminAnalyticsService service,
            CancellationToken ct) =>
        {
            var created = await service.CreateBadgeAsync(req, ct);
            return Results.Created($"/api/v1/admin/badges/{created.Id}", created);
        })
        .Produces<AdminBadgeDto>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict);

        badges.MapPut("/{badgeId:guid}", async (
            Guid badgeId,
            UpsertBadgeRequest req,
            IAdminAnalyticsService service,
            CancellationToken ct) =>
            Results.Ok(await service.UpdateBadgeAsync(badgeId, req, ct)))
            .Produces<AdminBadgeDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        badges.MapPost("/{badgeId:guid}/icon", async (
            Guid badgeId,
            IFormFile file,
            IAdminAnalyticsService service,
            CancellationToken ct) =>
        {
            await using var stream = file.OpenReadStream();
            var updated = await service.UploadBadgeIconAsync(
                badgeId,
                stream,
                file.FileName,
                file.ContentType,
                file.Length,
                ct);
            return Results.Ok(updated);
        })
        .DisableAntiforgery()
        .WithMetadata(new RequestSizeLimitAttribute(3 * 1024 * 1024))
        .Produces<AdminBadgeDto>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound);

        badges.MapDelete("/{badgeId:guid}", async (
            Guid badgeId,
            IAdminAnalyticsService service,
            CancellationToken ct) =>
        {
            await service.DeleteBadgeAsync(badgeId, ct);
            return Results.NoContent();
        })
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }
}
