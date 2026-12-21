using System.Security.Claims;
using CodeLearn.Analytics.DTOs.Client;
using CodeLearn.Analytics.Services.Client;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Api.Modules.Analytics.Endpoints.Client;

public static class AnalyticsEndpoints
{
    public static IEndpointRouteBuilder MapAnalyticsClientEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/analytics")
            .WithTags("Client - Analytics");

        group.MapGet("/dashboard", async (
            ClaimsPrincipal user,
            IAnalyticsService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetClientDashboardAsync(GetRequiredUserId(user), ct)))
            .RequireAuthorization()
            .Produces<ClientDashboardDto>(StatusCodes.Status200OK);

        group.MapGet("/leaderboard", async (
            string? period,
            ClaimsPrincipal user,
            IAnalyticsService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetLeaderboardAsync(TryGetUserId(user), period, ct)))
            .Produces<IReadOnlyList<LeaderboardEntryDto>>(StatusCodes.Status200OK);

        group.MapGet("/learners/{userId:guid}/profile", async (
            Guid userId,
            IAnalyticsService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetPublicLearnerProfileAsync(userId, ct)))
            .Produces<PublicLearnerProfileDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/activity-heatmap", async (
            int? days,
            ClaimsPrincipal user,
            IAnalyticsService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetMyActivityHeatmapAsync(GetRequiredUserId(user), days ?? 365, ct)))
            .RequireAuthorization()
            .Produces<ActivityHeatmapDto>(StatusCodes.Status200OK);

        group.MapGet("/learners/{userId:guid}/activity-heatmap", async (
            Guid userId,
            int? days,
            IAnalyticsService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetPublicActivityHeatmapAsync(userId, days ?? 365, ct)))
            .Produces<ActivityHeatmapDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/achievements", async (
            ClaimsPrincipal user,
            IAnalyticsService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetAchievementsAsync(GetRequiredUserId(user), ct)))
            .RequireAuthorization()
            .Produces<AchievementsResponseDto>(StatusCodes.Status200OK);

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
            throw new UnauthorizedException("Token không chứa định danh người dùng hợp lệ.", "UNAUTHORIZED");
        }
        return id;
    }
}
