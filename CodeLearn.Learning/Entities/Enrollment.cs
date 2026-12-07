namespace CodeLearn.Learning.Entities;

// Lịch sử đăng ký khóa học (khóa kép user_id + course_id để chặn đăng ký trùng theo BR-05).
public sealed class Enrollment
{
    public Guid UserId { get; set; }
    public Guid CourseId { get; set; }
    public DateTimeOffset EnrolledAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    public Course Course { get; set; } = null!;
}
