using CodeLearn.Learning.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Learning.Configurations;

public sealed class LessonConfiguration : IEntityTypeConfiguration<Lesson>
{
    public void Configure(EntityTypeBuilder<Lesson> builder)
    {
        builder.ToTable("lessons", t =>
        {
            t.HasCheckConstraint("ck_lessons_embedding_status", "embedding_status IN ('Pending', 'Synced', 'Failed')");
            t.HasCheckConstraint("ck_lessons_type", "lesson_type IN ('Theory', 'Practice', 'Quiz')");
            t.HasCheckConstraint("ck_lessons_pass_score_percent", "pass_score_percent BETWEEN 50 AND 100");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.ChapterId).HasColumnName("chapter_id").IsRequired();
        builder.Property(x => x.Title).HasColumnName("title").HasMaxLength(255).IsRequired();
        builder.Property(x => x.Slug).HasColumnName("slug").HasMaxLength(255).IsRequired();
        builder.Property(x => x.ContentMarkdown).HasColumnName("content_markdown").IsRequired();
        builder.Property(x => x.VideoUrl).HasColumnName("video_url");
        builder.Property(x => x.DurationMinutes).HasColumnName("duration_minutes");
        builder.Property(x => x.OrderIndex).HasColumnName("order_index").IsRequired();
        builder.Property(x => x.LessonType).HasColumnName("lesson_type").HasMaxLength(20).HasDefaultValue("Theory").IsRequired();
        builder.Property(x => x.ProblemId).HasColumnName("problem_id");
        builder.Property(x => x.PassScorePercent).HasColumnName("pass_score_percent").HasDefaultValue(80).IsRequired();
        builder.Property(x => x.QuizQuestionCount).HasColumnName("quiz_question_count");
        builder.Property(x => x.IsPublished).HasColumnName("is_published").HasDefaultValue(true).IsRequired();
        builder.Property(x => x.EmbeddingStatus).HasColumnName("embedding_status").HasMaxLength(20).HasDefaultValue("Pending").IsRequired();
        builder.Property(x => x.LastEmbeddedAt).HasColumnName("last_embedded_at");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(x => new { x.ChapterId, x.OrderIndex }).IsUnique();
        builder.HasQueryFilter(x => x.Chapter.Course.DeletedAt == null);

        builder.HasOne(x => x.Chapter)
            .WithMany(c => c.Lessons)
            .HasForeignKey(x => x.ChapterId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
