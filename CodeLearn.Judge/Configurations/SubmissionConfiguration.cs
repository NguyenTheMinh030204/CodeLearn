using CodeLearn.Judge.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Judge.Configurations;

public sealed class SubmissionConfiguration : IEntityTypeConfiguration<Submission>
{
    public void Configure(EntityTypeBuilder<Submission> builder)
    {
        builder.ToTable("submissions", t =>
        {
            t.HasCheckConstraint(
                "ck_submissions_status",
                "status IN ('Pending', 'Running', 'Accepted', 'Wrong Answer', 'Compilation Error', 'Runtime Error', 'Time Limit Exceeded', 'Memory Limit Exceeded', 'System Error')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.Code).HasColumnName("code").HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();

        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.ProblemId).HasColumnName("problem_id").IsRequired();
        builder.Property(x => x.LanguageId).HasColumnName("language_id").IsRequired();
        builder.Property(x => x.SourceCode).HasColumnName("source_code").IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(30).HasDefaultValue("Pending").IsRequired();
        builder.Property(x => x.ExecutionTimeMs).HasColumnName("execution_time_ms");
        builder.Property(x => x.MemoryUsedKb).HasColumnName("memory_used_kb");
        builder.Property(x => x.CompileOutput).HasColumnName("compile_output");
        builder.Property(x => x.ErrorMessage).HasColumnName("error_message");
        builder.Property(x => x.IsOvertime).HasColumnName("is_overtime").HasDefaultValue(false).IsRequired();
        builder.Property(x => x.SubmittedAt).HasColumnName("submitted_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.JudgedAt).HasColumnName("judged_at");
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(x => new { x.UserId, x.SubmittedAt });
        builder.HasIndex(x => x.SubmittedAt);
        builder.HasIndex(x => new { x.UserId, x.ProblemId, x.Status });
        builder.HasIndex(x => new { x.Status, x.SubmittedAt });

        builder.HasOne(x => x.Problem)
            .WithMany(p => p.Submissions)
            .HasForeignKey(x => x.ProblemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Language)
            .WithMany()
            .HasForeignKey(x => x.LanguageId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
