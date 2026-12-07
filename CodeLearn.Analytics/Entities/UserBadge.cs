namespace CodeLearn.Analytics.Entities;

public sealed class UserBadge
{
    public Guid UserId { get; set; }
    public Guid BadgeId { get; set; }
    public DateTimeOffset EarnedAt { get; set; }

    public Badge Badge { get; set; } = null!;
}
