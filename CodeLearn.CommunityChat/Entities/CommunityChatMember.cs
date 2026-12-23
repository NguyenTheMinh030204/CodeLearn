using CodeLearn.Shared.Entities;

namespace CodeLearn.CommunityChat.Entities;

// Thành viên đã bấm "Tham gia chat" trong phòng chat cộng đồng.
public sealed class CommunityChatMember : BaseEntity
{
    public Guid UserId { get; set; }
    public string? ChatBadge { get; set; }
    public string? NameColor { get; set; }
    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastReadAt { get; set; }
    public DateTimeOffset? MutedUntil { get; set; }
}
