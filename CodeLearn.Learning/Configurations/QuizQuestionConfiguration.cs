using CodeLearn.Learning.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Learning.Configurations;

public sealed class QuizQuestionConfiguration : IEntityTypeConfiguration<QuizQuestion>
{
    public void Configure(EntityTypeBuilder<QuizQuestion> builder)
    {
        builder.ToTable("quiz_questions");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.LessonId).HasColumnName("lesson_id").IsRequired();
        builder.Property(x => x.RelatedLessonId).HasColumnName("related_lesson_id");
        builder.Property(x => x.ContentMarkdown).HasColumnName("content_markdown").IsRequired();
        builder.Property(x => x.Explanation).HasColumnName("explanation");
        builder.Property(x => x.OrderIndex).HasColumnName("order_index").IsRequired();
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasDefaultValue(true).IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()").IsRequired();

        builder.HasIndex(x => new { x.LessonId, x.OrderIndex });
        builder.HasQueryFilter(x => x.Lesson.Chapter.Course.DeletedAt == null);

        builder.HasOne(x => x.Lesson)
            .WithMany(l => l.QuizQuestions)
            .HasForeignKey(x => x.LessonId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.RelatedLesson)
            .WithMany()
            .HasForeignKey(x => x.RelatedLessonId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
