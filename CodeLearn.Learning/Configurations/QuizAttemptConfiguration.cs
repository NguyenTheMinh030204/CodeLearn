using CodeLearn.Learning.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Learning.Configurations;

public sealed class QuizAttemptConfiguration : IEntityTypeConfiguration<QuizAttempt>
{
    public void Configure(EntityTypeBuilder<QuizAttempt> builder)
    {
        builder.ToTable("quiz_attempts", t =>
        {
            t.HasCheckConstraint("ck_quiz_attempts_status", "status IN ('InProgress', 'Submitted')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.LessonId).HasColumnName("lesson_id").IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).HasDefaultValue("InProgress").IsRequired();
        builder.Property(x => x.QuestionIdsJson).HasColumnName("question_ids_json").HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb").IsRequired();
        builder.Property(x => x.AnswersJson).HasColumnName("answers_json").HasColumnType("jsonb");
        builder.Property(x => x.CorrectCount).HasColumnName("correct_count").HasDefaultValue(0).IsRequired();
        builder.Property(x => x.TotalQuestions).HasColumnName("total_questions").HasDefaultValue(0).IsRequired();
        builder.Property(x => x.ScorePercent).HasColumnName("score_percent").HasDefaultValue(0).IsRequired();
        builder.Property(x => x.IsPassed).HasColumnName("is_passed").HasDefaultValue(false).IsRequired();
        builder.Property(x => x.StartedAt).HasColumnName("started_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.SubmittedAt).HasColumnName("submitted_at");

        builder.HasIndex(x => new { x.UserId, x.LessonId, x.StartedAt });
        builder.HasQueryFilter(x => x.Lesson.Chapter.Course.DeletedAt == null);

        builder.HasOne(x => x.Lesson)
            .WithMany(l => l.QuizAttempts)
            .HasForeignKey(x => x.LessonId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
