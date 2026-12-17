namespace CodeLearn.Judge.Entities;

public sealed class ContestParticipant
{
    public Guid ContestId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset RegisteredAt { get; set; } = DateTimeOffset.UtcNow;

    public Contest Contest { get; set; } = null!;
}
