using CodeLearn.Judge.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Judge.Configurations;

public sealed class ProblemAttemptConfiguration : IEntityTypeConfiguration<ProblemAttempt>
{
    public void Configure(EntityTypeBuilder<ProblemAttempt> builder)
    {
        builder.ToTable("problem_attempts");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.ProblemId).HasColumnName("problem_id").IsRequired();
        builder.Property(x => x.StartedAt).HasColumnName("started_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.DeadlineAt).HasColumnName("deadline_at").IsRequired();

        builder.HasIndex(x => new { x.UserId, x.ProblemId }).IsUnique();

        builder.HasOne(x => x.Problem)
            .WithMany()
            .HasForeignKey(x => x.ProblemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
