using StackExchange.Redis;

namespace CodeLearn.Shared.Caching;

// Triển khai IRedisCacheService trên StackExchange.Redis, hỗ trợ DI và unit test.
public sealed class RedisCacheService(IConnectionMultiplexer connectionMultiplexer) : IRedisCacheService
{
    private readonly IDatabase _db = connectionMultiplexer.GetDatabase();

    public async Task SetAsync(string key, string value, TimeSpan? expiry = null)
    {
        var expiration = expiry.HasValue ? (Expiration)expiry.Value : Expiration.Default;
        await _db.StringSetAsync(key, value, expiration);
    }

    public async Task<string?> GetAsync(string key)
    {
        var value = await _db.StringGetAsync(key);
        return value.HasValue ? value.ToString() : null;
    }

    public async Task<string?> GetAndDeleteAsync(string key)
    {
        var value = await _db.StringGetDeleteAsync(key);
        return value.HasValue ? value.ToString() : null;
    }

    public async Task<bool> DeleteAsync(string key)
    {
        return await _db.KeyDeleteAsync(key);
    }

    public async Task<bool> ExistsAsync(string key)
    {
        return await _db.KeyExistsAsync(key);
    }

    private const string IncrementWithExpiryLua = """
        local current = redis.call('INCR', KEYS[1])
        if current == 1 and tonumber(ARGV[1]) > 0 then
            redis.call('PEXPIRE', KEYS[1], ARGV[1])
        end
        return current
        """;

    public async Task<long> IncrementAsync(string key, TimeSpan? expiry = null)
    {
        var ttlMs = expiry.HasValue ? (long)Math.Ceiling(expiry.Value.TotalMilliseconds) : 0L;
        var result = await _db.ScriptEvaluateAsync(
            IncrementWithExpiryLua,
            [(RedisKey)key],
            [ttlMs]);
        return (long)result;
    }

    public Task<bool> TryAcquireLockAsync(string key, string value, TimeSpan expiry)
        => _db.StringSetAsync(key, value, expiry, When.NotExists);
}
