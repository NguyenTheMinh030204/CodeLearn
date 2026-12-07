using CodeLearn.Learning.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Learning.Configurations;

public sealed class LessonProgressConfiguration : IEntityTypeConfiguration<LessonProgress>
{
    public void Configure(EntityTypeBuilder<LessonProgress> builder)
    {
        builder.ToTable("lesson_progresses");

        builder.HasKey(x => new { x.UserId, x.LessonId });
        builder.Property(x => x.UserId).HasColumnName("user_id");
        builder.Property(x => x.LessonId).HasColumnName("lesson_id");
        builder.Property(x => x.IsCompleted).HasColumnName("is_completed").HasDefaultValue(false).IsRequired();
        builder.Property(x => x.CompletedAt).HasColumnName("completed_at");
        builder.Property(x => x.LastAccessedAt).HasColumnName("last_accessed_at").HasDefaultValueSql("NOW()").IsRequired();

        builder.HasOne(x => x.Lesson)
            .WithMany(l => l.LessonProgresses)
            .HasForeignKey(x => x.LessonId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
