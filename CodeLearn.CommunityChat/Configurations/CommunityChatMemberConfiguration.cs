using CodeLearn.CommunityChat.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.CommunityChat.Configurations;

public sealed class CommunityChatMemberConfiguration : IEntityTypeConfiguration<CommunityChatMember>
{
    public void Configure(EntityTypeBuilder<CommunityChatMember> builder)
    {
        builder.ToTable("community_chat_members");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.ChatBadge).HasColumnName("chat_badge").HasMaxLength(40);
        builder.Property(x => x.NameColor).HasColumnName("name_color").HasMaxLength(20);
        builder.Property(x => x.JoinedAt).HasColumnName("joined_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.LastReadAt).HasColumnName("last_read_at");
        builder.Property(x => x.MutedUntil).HasColumnName("muted_until");

        builder.HasIndex(x => x.UserId).IsUnique();
    }
}
