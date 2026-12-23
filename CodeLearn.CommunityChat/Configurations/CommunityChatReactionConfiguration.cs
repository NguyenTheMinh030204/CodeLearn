using CodeLearn.CommunityChat.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.CommunityChat.Configurations;

public sealed class CommunityChatReactionConfiguration : IEntityTypeConfiguration<CommunityChatReaction>
{
    public void Configure(EntityTypeBuilder<CommunityChatReaction> builder)
    {
        builder.ToTable("community_chat_reactions");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        builder.Property(x => x.MessageId).HasColumnName("message_id").IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.Emoji).HasColumnName("emoji").HasMaxLength(16).IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()").IsRequired();

        builder.HasOne(x => x.Message)
            .WithMany(x => x.Reactions)
            .HasForeignKey(x => x.MessageId)
            .OnDelete(DeleteBehavior.Cascade);

        // Mỗi người dùng giữ tối đa 1 cảm xúc trên mỗi tin nhắn kiểu Messenger.
        builder.HasIndex(x => new { x.MessageId, x.UserId }).IsUnique();
    }
}
