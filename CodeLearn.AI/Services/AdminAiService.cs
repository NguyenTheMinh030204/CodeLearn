using CodeLearn.AI.Data;
using CodeLearn.AI.DTOs;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.AI.Services;

public sealed class AdminAiService(IAiDbContext db) : IAdminAiService
{
    public async Task<AdminAiMonitoringDto> GetMonitoringAsync(CancellationToken ct = default)
    {
        var lessons = await db.GetAdminAiLessonRagStatusesAsync(ct);

        var totalConversations = await db.AiConversations
            .AsNoTracking()
            .CountAsync(ct);

        var rawLogs = await db.AiUsageLogs
            .AsNoTracking()
            .OrderByDescending(l => l.CreatedAt)
            .Take(200)
            .Select(l => new { l.Id, l.UserId, l.Mode, l.TotalTokens, l.CreatedAt })
            .ToListAsync(ct);

        var userIds = rawLogs.Select(l => l.UserId).Distinct().ToList();
        var userNames = await db.GetAiUserNamesAsync(userIds, ct);

        var usageLogs = rawLogs
            .Select(l => new AdminAiUsageLogDto(
                l.Id,
                l.UserId,
                userNames.GetValueOrDefault(l.UserId, "Người dùng"),
                l.Mode,
                l.TotalTokens,
                "Success",
                l.CreatedAt))
            .ToList();

        var groupedModes = await db.AiUsageLogs
            .AsNoTracking()
            .GroupBy(l => l.Mode)
            .Select(g => new
            {
                Mode = g.Key,
                Count = g.Count(),
                Tokens = g.Sum(x => x.TotalTokens)
            })
            .ToListAsync(ct);

        var modeMap = groupedModes.ToDictionary(x => x.Mode, StringComparer.Ordinal);
        var modeDistribution = AiPromptBuilder.ValidModes
            .Select(mode => modeMap.TryGetValue(mode, out var stat)
                ? new AdminAiModeDistributionDto(mode, stat.Count, stat.Tokens)
                : new AdminAiModeDistributionDto(mode, 0, 0))
            .ToList();

        return new AdminAiMonitoringDto(
            lessons,
            totalConversations,
            usageLogs,
            modeDistribution);
    }
}
