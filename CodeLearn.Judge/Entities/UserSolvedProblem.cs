namespace CodeLearn.Judge.Entities;

// Ghi nhận bài tập đã Accepted lần đầu để đảm bảo mỗi bài chỉ cộng điểm đúng 1 lần theo BR-13.
public sealed class UserSolvedProblem
{
    public Guid UserId { get; set; }
    public Guid ProblemId { get; set; }
    public Guid? FirstAcceptedSubmissionId { get; set; }
    public bool IsOvertime { get; set; }
    public int PointsAwarded { get; set; }
    public int? SolveDurationSeconds { get; set; }
    public DateTimeOffset SolvedAt { get; set; }

    public Problem Problem { get; set; } = null!;
    public Submission? FirstAcceptedSubmission { get; set; }
}
