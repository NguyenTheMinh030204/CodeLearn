using CodeLearn.Shared.Entities;

namespace CodeLearn.Judge.Entities;

public sealed class Contest : BaseEntity, IAuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset EndAt { get; set; }
    public int PenaltyMinutes { get; set; } = 20;
    public bool IsPublished { get; set; } = true;
    public bool RequireProctoring { get; set; }
    public int MaxViolations { get; set; } = 3;
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<ContestProblem> Problems { get; set; } = new List<ContestProblem>();
    public ICollection<ContestParticipant> Participants { get; set; } = new List<ContestParticipant>();
}
