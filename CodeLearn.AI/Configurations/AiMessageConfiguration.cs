using CodeLearn.AI.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.AI.Configurations;

public sealed class AiMessageConfiguration : IEntityTypeConfiguration<AiMessage>
{
    public void Configure(EntityTypeBuilder<AiMessage> builder)
    {
        builder.ToTable("ai_messages", t =>
        {
            t.HasCheckConstraint("ck_ai_messages_role", "role IN ('User', 'Assistant', 'System')");
            t.HasCheckConstraint(
                "ck_ai_messages_mode",
                "mode IS NULL OR mode IN ('Tutor', 'ExplainCode', 'DebugAssistant', 'Hint', 'CodeReview', 'LessonQA')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.ConversationId).HasColumnName("conversation_id").IsRequired();
        builder.Property(x => x.Role).HasColumnName("role").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Mode).HasColumnName("mode").HasMaxLength(30);
        builder.Property(x => x.Content).HasColumnName("content").IsRequired();
        builder.Property(x => x.CodeSnapshot).HasColumnName("code_snapshot");
        builder.Property(x => x.SubmissionId).HasColumnName("submission_id");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()").IsRequired();

        builder.HasOne(x => x.Conversation)
            .WithMany(c => c.Messages)
            .HasForeignKey(x => x.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
