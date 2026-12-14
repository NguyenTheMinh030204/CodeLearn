using CodeLearn.Api.Data;
using CodeLearn.Api.Modules.Audit.DTOs;
using CodeLearn.Shared.Models;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Api.Modules.Audit.Services;

public sealed class AuditLogService(CodeLearnDbContext db) : IAuditLogService
{
    private const int MaxPageSize = 100;

    public async Task<PaginatedResult<AuditLogDto>> GetLogsAsync(
        AuditLogFilterQuery query,
        CancellationToken ct = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);

        var logsQuery = db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = $"%{query.Search.Trim()}%";
            var matchingUserIds = await db.Users
                .AsNoTracking()
                .Where(u => EF.Functions.ILike(u.FullName, term))
                .Select(u => u.Id)
                .ToListAsync(ct);

            logsQuery = logsQuery.Where(x =>
                (x.ActorUserId != null && matchingUserIds.Contains(x.ActorUserId.Value)) ||
                EF.Functions.ILike(x.Action, term) ||
                (x.TargetType != null && EF.Functions.ILike(x.TargetType, term)) ||
                (x.TargetId != null && EF.Functions.ILike(x.TargetId, term)) ||
                (x.NewValue != null && EF.Functions.ILike(x.NewValue, term)));
        }

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            var action = query.Action.Trim();
            logsQuery = logsQuery.Where(x => EF.Functions.ILike(x.Action, $"%{action}%"));
        }

        if (!string.IsNullOrWhiteSpace(query.ActorRole))
        {
            var role = query.ActorRole.Trim();
            if (string.Equals(role, "Guest", StringComparison.OrdinalIgnoreCase))
            {
                logsQuery = logsQuery.Where(x => x.ActorUserId == null);
            }
            else
            {
                var roleUserIds = await db.Users
                    .AsNoTracking()
                    .Where(u => EF.Functions.ILike(u.Role, role))
                    .Select(u => u.Id)
                    .ToListAsync(ct);

                logsQuery = logsQuery.Where(x => x.ActorUserId != null && roleUserIds.Contains(x.ActorUserId.Value));
            }
        }

        if (!string.IsNullOrWhiteSpace(query.EntityName))
        {
            var entityName = query.EntityName.Trim();
            logsQuery = logsQuery.Where(x => x.TargetType == entityName);
        }

        if (query.FromDate.HasValue)
        {
            logsQuery = logsQuery.Where(x => x.CreatedAt >= query.FromDate.Value);
        }

        if (query.ToDate.HasValue)
        {
            logsQuery = logsQuery.Where(x => x.CreatedAt <= query.ToDate.Value);
        }

        var total = await logsQuery.CountAsync(ct);

        var rawItems = await logsQuery
            .OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var actorIds = rawItems
            .Where(x => x.ActorUserId.HasValue)
            .Select(x => x.ActorUserId!.Value)
            .Distinct()
            .ToList();

        var userInfos = actorIds.Count > 0
            ? await db.Users
                .AsNoTracking()
                .Where(u => actorIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => new { u.FullName, u.Role }, ct)
            : [];

        var items = rawItems
            .Select(x =>
            {
                var info = x.ActorUserId.HasValue && userInfos.TryGetValue(x.ActorUserId.Value, out var found)
                    ? found
                    : null;
                return new AuditLogDto(
                    x.Id,
                    x.ActorUserId,
                    info?.FullName,
                    info?.Role,
                    x.Action,
                    x.TargetType,
                    x.TargetId,
                    string.IsNullOrWhiteSpace(x.OldValue) ? "—" : x.OldValue,
                    string.IsNullOrWhiteSpace(x.NewValue) ? BuildFallbackDescription(x.Action, x.Status) : x.NewValue,
                    x.CreatedAt);
            })
            .ToList();

        return PaginatedResult<AuditLogDto>.Create(items, total, page, pageSize);
    }

    private static string BuildFallbackDescription(string action, string status)
    {
        var outcome = string.Equals(status, "Success", StringComparison.OrdinalIgnoreCase)
            ? "Thành công"
            : "Thất bại";
        return $"{action.Replace('_', ' ')} ({outcome})";
    }
}
