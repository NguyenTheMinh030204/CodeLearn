using System.Globalization;
using CodeLearn.Shared.Presence;
using StackExchange.Redis;

namespace CodeLearn.Api.Infrastructure;

public sealed class RedisUserPresenceService(IConnectionMultiplexer redis) : IUserPresenceService
{
    private static readonly TimeSpan ApiActiveTtl = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan ConnectionSetTtl = TimeSpan.FromHours(12);
    private static readonly TimeSpan LastSeenTtl = TimeSpan.FromDays(30);
    private const string OnlineZSetKey = "presence:online_zset";

    private static string ActiveKey(Guid userId) => $"presence:user:{userId:N}";
    private static string ConnSetKey(Guid userId) => $"presence:conns:{userId:N}";
    private static string LastSeenKey(Guid userId) => $"presence:last_seen:{userId:N}";

    public async Task TouchAsync(Guid userId, CancellationToken ct = default)
    {
        try
        {
            var db = redis.GetDatabase();
            var now = DateTimeOffset.UtcNow;
            var batch = db.CreateBatch();
            _ = batch.StringSetAsync(ActiveKey(userId), "1", ApiActiveTtl);
            _ = batch.StringSetAsync(LastSeenKey(userId), now.ToString("O", CultureInfo.InvariantCulture), LastSeenTtl);
            _ = batch.SortedSetAddAsync(OnlineZSetKey, userId.ToString("N"), now.ToUnixTimeSeconds());
            batch.Execute();
            await Task.CompletedTask;
        }
        catch
        {
            // Bỏ qua lỗi Redis tạm thời để không ảnh hưởng luồng request chính.
        }
    }

    public async Task MarkConnectedAsync(Guid userId, string connectionId, CancellationToken ct = default)
    {
        try
        {
            var db = redis.GetDatabase();
            var now = DateTimeOffset.UtcNow;
            var batch = db.CreateBatch();
            _ = batch.SetAddAsync(ConnSetKey(userId), connectionId);
            _ = batch.KeyExpireAsync(ConnSetKey(userId), ConnectionSetTtl);
            _ = batch.StringSetAsync(LastSeenKey(userId), now.ToString("O", CultureInfo.InvariantCulture), LastSeenTtl);
            _ = batch.SortedSetAddAsync(OnlineZSetKey, userId.ToString("N"), now.ToUnixTimeSeconds() + 43200);
            batch.Execute();
            await Task.CompletedTask;
        }
        catch
        {
            // Bỏ qua lỗi Redis tạm thời.
        }
    }

    public async Task MarkDisconnectedAsync(Guid userId, string connectionId, CancellationToken ct = default)
    {
        try
        {
            var db = redis.GetDatabase();
            var now = DateTimeOffset.UtcNow;
            await db.SetRemoveAsync(ConnSetKey(userId), connectionId);
            var remaining = await db.SetLengthAsync(ConnSetKey(userId));
            await db.StringSetAsync(LastSeenKey(userId), now.ToString("O", CultureInfo.InvariantCulture), LastSeenTtl);

            if (remaining <= 0)
            {
                await db.SortedSetAddAsync(OnlineZSetKey, userId.ToString("N"), now.ToUnixTimeSeconds());
            }
        }
        catch
        {
            // Bỏ qua lỗi Redis tạm thời.
        }
    }

    public async Task<IReadOnlyDictionary<Guid, UserPresenceInfo>> GetPresenceAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken ct = default)
    {
        var distinct = userIds.Distinct().ToList();
        var result = new Dictionary<Guid, UserPresenceInfo>(distinct.Count);
        if (distinct.Count == 0)
        {
            return result;
        }

        try
        {
            var db = redis.GetDatabase();
            var batch = db.CreateBatch();
            var tasks = distinct.Select(id => new
            {
                UserId = id,
                ActiveTask = batch.KeyExistsAsync(ActiveKey(id)),
                ConnCountTask = batch.SetLengthAsync(ConnSetKey(id)),
                LastSeenTask = batch.StringGetAsync(LastSeenKey(id)),
            }).ToList();

            batch.Execute();
            await Task.WhenAll(tasks.SelectMany(t => new Task[] { t.ActiveTask, t.ConnCountTask, t.LastSeenTask }));

            foreach (var item in tasks)
            {
                var isOnline = item.ActiveTask.Result || item.ConnCountTask.Result > 0;
                DateTimeOffset? lastActive = null;
                if (item.LastSeenTask.Result.HasValue &&
                    DateTimeOffset.TryParse(
                        item.LastSeenTask.Result.ToString(),
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind,
                        out var parsed))
                {
                    lastActive = parsed;
                }

                result[item.UserId] = new UserPresenceInfo(isOnline, lastActive);
            }
        }
        catch
        {
            foreach (var id in distinct)
            {
                result[id] = new UserPresenceInfo(false, null);
            }
        }

        return result;
    }

    public async Task<int> GetOnlineCountAsync(CancellationToken ct = default)
    {
        try
        {
            var db = redis.GetDatabase();
            var cutoff = DateTimeOffset.UtcNow.Add(-ApiActiveTtl).ToUnixTimeSeconds();
            await db.SortedSetRemoveRangeByScoreAsync(OnlineZSetKey, double.NegativeInfinity, cutoff);
            return (int)await db.SortedSetLengthAsync(OnlineZSetKey);
        }
        catch
        {
            return 0;
        }
    }
}
