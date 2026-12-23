using CodeLearn.AI.DTOs;
using CodeLearn.AI.Services;

namespace CodeLearn.Api.Modules.AI.Endpoints.Admin;

public static class AdminAiEndpoints
{
    public static IEndpointRouteBuilder MapAdminAiEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/ai")
            .WithTags("Admin - AI")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));

        group.MapGet("/monitoring", async (IAdminAiService service, CancellationToken ct) =>
            Results.Ok(await service.GetMonitoringAsync(ct)))
            .Produces<AdminAiMonitoringDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return app;
    }
}
