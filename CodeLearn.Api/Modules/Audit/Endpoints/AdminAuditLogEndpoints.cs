using CodeLearn.Api.Modules.Audit.DTOs;
using CodeLearn.Api.Modules.Audit.Services;
using CodeLearn.Shared.Models;

namespace CodeLearn.Api.Modules.Audit.Endpoints;

public static class AdminAuditLogEndpoints
{
    public static IEndpointRouteBuilder MapAdminAuditLogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/audit-logs")
            .WithTags("Admin - Audit Logs")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));

        group.MapGet("/", async (
            [AsParameters] AuditLogFilterQuery query,
            IAuditLogService auditLogService,
            CancellationToken ct) =>
            Results.Ok(await auditLogService.GetLogsAsync(query, ct)))
            .Produces<PaginatedResult<AuditLogDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return app;
    }
}
