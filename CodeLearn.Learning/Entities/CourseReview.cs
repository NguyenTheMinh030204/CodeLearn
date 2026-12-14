using CodeLearn.Shared.Entities;

namespace CodeLearn.Learning.Entities;

public sealed class CourseReview : BaseEntity
{
    public Guid CourseId { get; set; }
    public Guid UserId { get; set; }
    public int Rating { get; set; }
    public string? Comment { get; set; }
    public string? AdminReply { get; set; }
    public DateTimeOffset? AdminRepliedAt { get; set; }
    public Guid? AdminRepliedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Course Course { get; set; } = null!;
}
