using CodeLearn.Shared.Entities;

namespace CodeLearn.AI.Entities;

public sealed class AiUsageLog : BaseEntity
{
    public Guid UserId { get; set; }
    public string Mode { get; set; } = string.Empty;
    public int TotalTokens { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
