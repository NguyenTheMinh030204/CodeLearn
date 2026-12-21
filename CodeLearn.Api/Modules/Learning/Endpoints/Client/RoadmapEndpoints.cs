using System.Security.Claims;
using CodeLearn.Learning.DTOs;
using CodeLearn.Learning.Services.Roadmap;

namespace CodeLearn.Api.Modules.Learning.Endpoints.Client;

public static class RoadmapEndpoints
{
    public static IEndpointRouteBuilder MapRoadmapClientEndpoints(this IEndpointRouteBuilder app)
    {
        var clientGroup = app.MapGroup("/api/v1/roadmaps")
            .WithTags("Client - Roadmaps");

        clientGroup.MapGet("/", async (
            ClaimsPrincipal user,
            IRoadmapService roadmapService,
            CancellationToken ct) =>
            Results.Ok(await roadmapService.GetPublishedRoadmapsAsync(TryGetUserId(user), ct)))
            .AllowAnonymous()
            .Produces<IReadOnlyList<RoadmapDto>>(StatusCodes.Status200OK);

        return app;
    }

    private static Guid? TryGetUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var id) ? id : null;
    }
}
