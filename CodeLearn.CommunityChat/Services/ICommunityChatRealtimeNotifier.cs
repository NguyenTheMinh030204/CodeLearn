using CodeLearn.CommunityChat.DTOs;

namespace CodeLearn.CommunityChat.Services;

// Tách interface phát sự kiện real-time để module không phụ thuộc trực tiếp vào SignalR.
public interface ICommunityChatRealtimeNotifier
{
    Task BroadcastMessageCreatedAsync(CommunityChatMessageDto message, CancellationToken ct = default);
    Task BroadcastMessageUpdatedAsync(CommunityChatMessageDto message, CancellationToken ct = default);
    Task NotifyMemberMuteChangedAsync(Guid userId, DateTimeOffset? mutedUntil, CancellationToken ct = default);
    Task NotifyMemberAppearanceUpdatedAsync(Guid userId, string? chatBadge, string? nameColor, CancellationToken ct = default);
    Task NotifyMemberJoinedAsync(CommunityChatMemberDto member, CancellationToken ct = default);
}
