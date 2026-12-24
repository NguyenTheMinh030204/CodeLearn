using CodeLearn.Shared.Entities;

namespace CodeLearn.Judge.Entities;

public sealed class ContestViolationLog : BaseEntity
{
    public Guid ContestId { get; set; }
    public Guid UserId { get; set; }
    public string ViolationType { get; set; } = string.Empty;
    public string? Details { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Contest Contest { get; set; } = null!;
}
