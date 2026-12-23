namespace CodeLearn.Shared.Caching;

// Tập trung key Redis dùng chung giữa các module để tránh lệch key khi xóa cache.
public static class RedisCacheKeys
{
    public const string Categories = "learning:categories";
    public const string Faqs = "learning:faqs";
    public const string PublishedRoadmaps = "learning:roadmaps:published";
    public const string ActiveLanguages = "judge:languages:active";
    public const string PublishedContests = "judge:contests:published";
    public const string AdminDashboard = "analytics:admin:dashboard";
    public const string BadgesCatalog = "analytics:badges:all";

    public static string ContestStandings(Guid contestId) => $"contest:standings:{contestId:N}";
    public static string SubmitLock(Guid userId, Guid problemId) => $"lock:submit:{userId:N}:{problemId:N}";
    public static string SubmitIdempotency(Guid userId, string key) => $"idempotency:submit:{userId:N}:{key}";
}
