using CodeLearn.CommunityChat.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.CommunityChat.Configurations;

public sealed class CommunityChatMessageConfiguration : IEntityTypeConfiguration<CommunityChatMessage>
{
    public void Configure(EntityTypeBuilder<CommunityChatMessage> builder)
    {
        builder.ToTable("community_chat_messages");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.Content).HasColumnName("content").HasMaxLength(1000).IsRequired();
        builder.Property(x => x.ImageUrl).HasColumnName("image_url").HasMaxLength(500);
        builder.Property(x => x.ReplyToMessageId).HasColumnName("reply_to_message_id");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.RecalledAt).HasColumnName("recalled_at");
        builder.Property(x => x.RemovedAt).HasColumnName("removed_at");
        builder.Property(x => x.RemovedByUserId).HasColumnName("removed_by_user_id");
        builder.Property(x => x.RemovalReason).HasColumnName("removal_reason").HasMaxLength(300);

        builder.HasOne(x => x.ReplyToMessage)
            .WithMany()
            .HasForeignKey(x => x.ReplyToMessageId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => x.CreatedAt);
        builder.HasIndex(x => x.UserId);
    }
}
