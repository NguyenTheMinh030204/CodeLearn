using CodeLearn.Api.Modules.Audit.DTOs;
using CodeLearn.Shared.Models;

namespace CodeLearn.Api.Modules.Audit.Services;

public interface IAuditLogService
{
    Task<PaginatedResult<AuditLogDto>> GetLogsAsync(AuditLogFilterQuery query, CancellationToken ct = default);
}
