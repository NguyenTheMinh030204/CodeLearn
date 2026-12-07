using CodeLearn.AI.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.AI.Configurations;

public sealed class AiConversationConfiguration : IEntityTypeConfiguration<AiConversation>
{
    public void Configure(EntityTypeBuilder<AiConversation> builder)
    {
        builder.ToTable("ai_conversations", t =>
        {
            t.HasCheckConstraint(
                "ck_ai_conversations_mode",
                "mode IN ('Tutor', 'ExplainCode', 'DebugAssistant', 'Hint', 'CodeReview', 'LessonQA')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.Mode).HasColumnName("mode").HasMaxLength(30).IsRequired();
        builder.Property(x => x.Title).HasColumnName("title").HasMaxLength(255).IsRequired();
        builder.Property(x => x.CourseId).HasColumnName("course_id");
        builder.Property(x => x.LessonId).HasColumnName("lesson_id");
        builder.Property(x => x.ProblemId).HasColumnName("problem_id");
        builder.Property(x => x.LanguageId).HasColumnName("language_id");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()").IsRequired();
    }
}
