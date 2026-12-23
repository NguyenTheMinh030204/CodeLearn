using CodeLearn.AI.DTOs;

namespace CodeLearn.AI.Services;

public interface IAdminAiService
{
    Task<AdminAiMonitoringDto> GetMonitoringAsync(CancellationToken ct = default);
}
