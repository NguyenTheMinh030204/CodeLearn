namespace CodeLearn.Judge.Entities;

public sealed class ContestParticipant
{
    public Guid ContestId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset RegisteredAt { get; set; } = DateTimeOffset.UtcNow;
    public int ViolationCount { get; set; }
    public bool IsLocked { get; set; }
    public DateTimeOffset? LockedAt { get; set; }
    public string? LockReason { get; set; }
    public Guid? UnlockedBy { get; set; }
    public DateTimeOffset? UnlockedAt { get; set; }

    public Contest Contest { get; set; } = null!;
}
