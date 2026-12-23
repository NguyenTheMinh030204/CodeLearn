using CodeLearn.Api.Modules.CommunityChat.Hubs;
using CodeLearn.CommunityChat.DTOs;
using CodeLearn.CommunityChat.Services;
using Microsoft.AspNetCore.SignalR;

namespace CodeLearn.Api.Modules.CommunityChat.Services;

public sealed class CommunityChatRealtimeNotifier(
    IHubContext<CommunityChatHub> hubContext) : ICommunityChatRealtimeNotifier
{
    public Task BroadcastMessageCreatedAsync(CommunityChatMessageDto message, CancellationToken ct = default)
        => hubContext.Clients
            .Group(CommunityChatHub.GlobalRoomGroup)
            .SendAsync("MessageCreated", message, ct);

    public Task BroadcastMessageUpdatedAsync(CommunityChatMessageDto message, CancellationToken ct = default)
        => hubContext.Clients
            .Group(CommunityChatHub.GlobalRoomGroup)
            .SendAsync("MessageUpdated", message, ct);

    public Task NotifyMemberMuteChangedAsync(Guid userId, DateTimeOffset? mutedUntil, CancellationToken ct = default)
        => hubContext.Clients
            .Group(CommunityChatHub.GetUserGroupName(userId))
            .SendAsync("MemberMuteChanged", new
            {
                isMuted = mutedUntil.HasValue && mutedUntil.Value > DateTimeOffset.UtcNow,
                mutedUntil
            }, ct);

    public Task NotifyMemberAppearanceUpdatedAsync(
        Guid userId,
        string? chatBadge,
        string? nameColor,
        CancellationToken ct = default)
        => hubContext.Clients
            .Group(CommunityChatHub.GlobalRoomGroup)
            .SendAsync("MemberAppearanceUpdated", new
            {
                userId,
                chatBadge,
                nameColor
            }, ct);

    public Task NotifyMemberJoinedAsync(CommunityChatMemberDto member, CancellationToken ct = default)
        => hubContext.Clients
            .Group(CommunityChatHub.GlobalRoomGroup)
            .SendAsync("MemberJoined", member, ct);
}
