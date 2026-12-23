using CodeLearn.Shared.Entities;

namespace CodeLearn.CommunityChat.Entities;

// Cảm xúc (reaction) của người dùng trên một tin nhắn cộng đồng.
public sealed class CommunityChatReaction : BaseEntity
{
    public Guid MessageId { get; set; }
    public Guid UserId { get; set; }
    public string Emoji { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public CommunityChatMessage Message { get; set; } = null!;
}
