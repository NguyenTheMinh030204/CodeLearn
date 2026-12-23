using CodeLearn.Shared.Entities;

namespace CodeLearn.CommunityChat.Entities;

// Tin nhắn chat cộng đồng: hỗ trợ văn bản, ảnh, reply, tự thu hồi (RecalledAt) và Admin gỡ (RemovedAt).
public sealed class CommunityChatMessage : BaseEntity
{
    public Guid UserId { get; set; }
    public string Content { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }
    public Guid? ReplyToMessageId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RecalledAt { get; set; }
    public DateTimeOffset? RemovedAt { get; set; }
    public Guid? RemovedByUserId { get; set; }
    public string? RemovalReason { get; set; }

    public CommunityChatMessage? ReplyToMessage { get; set; }
    public ICollection<CommunityChatReaction> Reactions { get; set; } = [];
}
