namespace CodeLearn.Learning.Entities;

public sealed class Enrollment
{
    public Guid UserId { get; set; }
    public Guid CourseId { get; set; }
    public DateTimeOffset EnrolledAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    public Course Course { get; set; } = null!;
}
