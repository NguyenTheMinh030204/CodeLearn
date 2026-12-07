using CodeLearn.Judge.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Judge.Configurations;

public sealed class TestCaseConfiguration : IEntityTypeConfiguration<TestCase>
{
    public void Configure(EntityTypeBuilder<TestCase> builder)
    {
        builder.ToTable("test_cases");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.ProblemId).HasColumnName("problem_id").IsRequired();
        builder.Property(x => x.Input).HasColumnName("input").HasDefaultValue(string.Empty).IsRequired();
        builder.Property(x => x.ExpectedOutput).HasColumnName("expected_output").IsRequired();
        builder.Property(x => x.IsSample).HasColumnName("is_sample").HasDefaultValue(false).IsRequired();
        builder.Property(x => x.Explanation).HasColumnName("explanation");
        builder.Property(x => x.OrderIndex).HasColumnName("order_index").HasDefaultValue(1).IsRequired();

        builder.HasIndex(x => new { x.ProblemId, x.OrderIndex }).IsUnique();

        builder.HasOne(x => x.Problem)
            .WithMany(p => p.TestCases)
            .HasForeignKey(x => x.ProblemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
