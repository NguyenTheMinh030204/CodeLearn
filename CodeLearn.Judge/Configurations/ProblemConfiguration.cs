using CodeLearn.Judge.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Judge.Configurations;

public sealed class ProblemConfiguration : IEntityTypeConfiguration<Problem>
{
    public void Configure(EntityTypeBuilder<Problem> builder)
    {
        builder.ToTable("problems", t =>
        {
            t.HasCheckConstraint("ck_problems_difficulty", "difficulty IN ('Easy', 'Medium', 'Hard')");
            t.HasCheckConstraint("ck_problems_time_limit", "time_limit_ms > 0");
            t.HasCheckConstraint("ck_problems_memory_limit", "memory_limit_kb > 0");
            t.HasCheckConstraint(
                "ck_problems_scope",
                "scope IN ('Practice', 'Lesson', 'Contest')");
            t.HasCheckConstraint(
                "ck_problems_type",
                "problem_type IN ('Algorithm', 'DatabaseSQL', 'ShellScript', 'FrontendLogic', 'FrontendUI', 'OOP', 'DebugFix', 'ApiBackend')");
            t.HasCheckConstraint("ck_problems_attempt_duration", "attempt_duration_minutes IS NULL OR attempt_duration_minutes > 0");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.CategoryId).HasColumnName("category_id").IsRequired();
        builder.Property(x => x.Scope).HasColumnName("scope").HasMaxLength(20).HasDefaultValue("Practice").IsRequired();
        builder.Property(x => x.LessonId).HasColumnName("lesson_id");

        builder.Property(x => x.Code).HasColumnName("code").HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();

        builder.Property(x => x.Title).HasColumnName("title").HasMaxLength(255).IsRequired();
        builder.Property(x => x.Slug).HasColumnName("slug").HasMaxLength(255).IsRequired();
        builder.HasIndex(x => x.Slug).IsUnique();

        builder.Property(x => x.DescriptionMarkdown).HasColumnName("description_markdown").IsRequired();
        builder.Property(x => x.Difficulty).HasColumnName("difficulty").HasMaxLength(20).IsRequired();
        builder.Property(x => x.TimeLimitMs).HasColumnName("time_limit_ms").HasDefaultValue(2000).IsRequired();
        builder.Property(x => x.MemoryLimitKb).HasColumnName("memory_limit_kb").HasDefaultValue(262144).IsRequired();
        builder.Property(x => x.ProblemType).HasColumnName("problem_type").HasMaxLength(30).HasDefaultValue("Algorithm").IsRequired();
        builder.Property(x => x.SqlInitScript).HasColumnName("sql_init_script");
        builder.Property(x => x.AttemptDurationMinutes).HasColumnName("attempt_duration_minutes");
        builder.Property(x => x.IsPublished).HasColumnName("is_published").HasDefaultValue(true).IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(x => new { x.IsPublished, x.LessonId });
        builder.HasIndex(x => new { x.IsPublished, x.Scope });
    }
}
