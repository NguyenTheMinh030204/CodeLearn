using CodeLearn.Judge.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Judge.Configurations;

public sealed class SubmissionTestResultConfiguration : IEntityTypeConfiguration<SubmissionTestResult>
{
    public void Configure(EntityTypeBuilder<SubmissionTestResult> builder)
    {
        builder.ToTable("submission_test_results", t =>
        {
            t.HasCheckConstraint(
                "ck_submission_test_results_status",
                "status IN ('Accepted', 'Wrong Answer', 'Compilation Error', 'Runtime Error', 'Time Limit Exceeded', 'Memory Limit Exceeded', 'System Error')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.SubmissionId).HasColumnName("submission_id").IsRequired();
        builder.Property(x => x.TestCaseId).HasColumnName("test_case_id").IsRequired();
        builder.Property(x => x.Judge0Token).HasColumnName("judge0_token").HasMaxLength(100);
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
        builder.Property(x => x.ExecutionTimeMs).HasColumnName("execution_time_ms");
        builder.Property(x => x.MemoryUsedKb).HasColumnName("memory_used_kb");
        builder.Property(x => x.ActualOutput).HasColumnName("actual_output");
        builder.Property(x => x.Stderr).HasColumnName("stderr");

        builder.HasIndex(x => new { x.SubmissionId, x.TestCaseId }).IsUnique();

        builder.HasOne(x => x.Submission)
            .WithMany(s => s.TestResults)
            .HasForeignKey(x => x.SubmissionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.TestCase)
            .WithMany()
            .HasForeignKey(x => x.TestCaseId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
