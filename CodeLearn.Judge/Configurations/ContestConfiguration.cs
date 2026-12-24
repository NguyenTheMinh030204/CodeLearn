using CodeLearn.Judge.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Judge.Configurations;

public sealed class ContestConfiguration : IEntityTypeConfiguration<Contest>
{
    public void Configure(EntityTypeBuilder<Contest> builder)
    {
        builder.ToTable("contests", t =>
        {
            t.HasCheckConstraint("ck_contests_time_range", "\"EndAt\" > \"StartAt\"");
            t.HasCheckConstraint("ck_contests_penalty_non_negative", "\"PenaltyMinutes\" >= 0");
            t.HasCheckConstraint("ck_contests_max_violations_positive", "\"MaxViolations\" >= 1");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Code)
            .IsRequired()
            .HasMaxLength(32);

        builder.Property(x => x.Title)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(x => x.Description)
            .HasMaxLength(2000);

        builder.Property(x => x.PenaltyMinutes)
            .HasDefaultValue(20);

        builder.Property(x => x.IsPublished)
            .HasDefaultValue(true);

        builder.Property(x => x.RequireProctoring)
            .HasDefaultValue(false);

        builder.Property(x => x.MaxViolations)
            .HasDefaultValue(3);

        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasIndex(x => new { x.IsPublished, x.StartAt, x.EndAt });
        builder.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class ContestProblemConfiguration : IEntityTypeConfiguration<ContestProblem>
{
    public void Configure(EntityTypeBuilder<ContestProblem> builder)
    {
        builder.ToTable("contest_problems", t =>
        {
            t.HasCheckConstraint("ck_contest_problems_points_non_negative", "\"Points\" >= 0");
        });

        builder.HasKey(x => new { x.ContestId, x.ProblemId });

        builder.Property(x => x.Label)
            .IsRequired()
            .HasMaxLength(8);

        builder.Property(x => x.Points)
            .HasDefaultValue(100);

        builder.HasOne(x => x.Contest)
            .WithMany(c => c.Problems)
            .HasForeignKey(x => x.ContestId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Problem)
            .WithMany()
            .HasForeignKey(x => x.ProblemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.ContestId, x.OrderIndex }).IsUnique();
        builder.HasIndex(x => new { x.ContestId, x.Label }).IsUnique();
    }
}

public sealed class ContestParticipantConfiguration : IEntityTypeConfiguration<ContestParticipant>
{
    public void Configure(EntityTypeBuilder<ContestParticipant> builder)
    {
        builder.ToTable("contest_participants", t =>
        {
            t.HasCheckConstraint("ck_contest_participants_violations_non_negative", "\"ViolationCount\" >= 0");
        });

        builder.HasKey(x => new { x.ContestId, x.UserId });

        builder.Property(x => x.ViolationCount)
            .HasDefaultValue(0);

        builder.Property(x => x.IsLocked)
            .HasDefaultValue(false);

        builder.Property(x => x.LockReason)
            .HasMaxLength(500);

        builder.HasOne(x => x.Contest)
            .WithMany(c => c.Participants)
            .HasForeignKey(x => x.ContestId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.UserId);
    }
}

public sealed class ContestViolationLogConfiguration : IEntityTypeConfiguration<ContestViolationLog>
{
    public void Configure(EntityTypeBuilder<ContestViolationLog> builder)
    {
        builder.ToTable("contest_violation_logs");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ViolationType)
            .IsRequired()
            .HasMaxLength(50);

        builder.Property(x => x.Details)
            .HasMaxLength(500);

        builder.HasOne(x => x.Contest)
            .WithMany()
            .HasForeignKey(x => x.ContestId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.ContestId, x.UserId, x.CreatedAt });
    }
}
