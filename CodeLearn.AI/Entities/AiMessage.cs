using CodeLearn.Shared.Entities;

namespace CodeLearn.AI.Entities;

public sealed class AiMessage : BaseEntity
{
    public Guid ConversationId { get; set; }
    public string Role { get; set; } = "User";
    public string? Mode { get; set; }
    public string Content { get; set; } = string.Empty;
    public string? CodeSnapshot { get; set; }
    public Guid? SubmissionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public AiConversation Conversation { get; set; } = null!;
}
