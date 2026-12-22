using CodeLearn.Judge.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Judge.Configurations;

public sealed class UserSolvedProblemConfiguration : IEntityTypeConfiguration<UserSolvedProblem>
{
    public void Configure(EntityTypeBuilder<UserSolvedProblem> builder)
    {
        builder.ToTable("user_solved_problems");

        builder.HasKey(x => new { x.UserId, x.ProblemId });
        builder.Property(x => x.UserId).HasColumnName("user_id");
        builder.Property(x => x.ProblemId).HasColumnName("problem_id");
        builder.Property(x => x.FirstAcceptedSubmissionId).HasColumnName("first_accepted_submission_id");
        builder.Property(x => x.IsOvertime).HasColumnName("is_overtime").HasDefaultValue(false).IsRequired();
        builder.Property(x => x.PointsAwarded).HasColumnName("points_awarded").HasDefaultValue(0).IsRequired();
        builder.Property(x => x.SolveDurationSeconds).HasColumnName("solve_duration_seconds");
        builder.Property(x => x.SolvedAt).HasColumnName("solved_at").HasDefaultValueSql("NOW()").IsRequired();

        builder.HasOne(x => x.Problem)
            .WithMany()
            .HasForeignKey(x => x.ProblemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.FirstAcceptedSubmission)
            .WithMany()
            .HasForeignKey(x => x.FirstAcceptedSubmissionId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
