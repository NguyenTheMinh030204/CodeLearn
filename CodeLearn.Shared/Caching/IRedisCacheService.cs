namespace CodeLearn.Shared.Caching;

// Abstraction cho thao tác cache trên Redis dùng chung giữa các module.
public interface IRedisCacheService
{
    Task SetAsync(string key, string value, TimeSpan? expiry = null);
    Task<string?> GetAsync(string key);
    Task<string?> GetAndDeleteAsync(string key);
    Task<bool> DeleteAsync(string key);
    Task<bool> ExistsAsync(string key);
    Task<long> IncrementAsync(string key, TimeSpan? expiry = null);
    Task<bool> TryAcquireLockAsync(string key, string value, TimeSpan expiry);
}
