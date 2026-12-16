using CodeLearn.Shared.Entities;

namespace CodeLearn.Judge.Entities;

// Lưu mốc thời gian bắt đầu làm bài của học viên để chống reset bộ đếm khi F5.
public sealed class ProblemAttempt : BaseEntity
{
    public Guid UserId { get; set; }
    public Guid ProblemId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset DeadlineAt { get; set; }

    public Problem Problem { get; set; } = null!;
}
