namespace CodeLearn.Shared.Presence;

public sealed record UserPresenceInfo(
    bool IsOnline,
    DateTimeOffset? LastActiveAt);

public interface IUserPresenceService
{
    Task TouchAsync(Guid userId, CancellationToken ct = default);
    Task MarkConnectedAsync(Guid userId, string connectionId, CancellationToken ct = default);
    Task MarkDisconnectedAsync(Guid userId, string connectionId, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, UserPresenceInfo>> GetPresenceAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken ct = default);
    Task<int> GetOnlineCountAsync(CancellationToken ct = default);
}
