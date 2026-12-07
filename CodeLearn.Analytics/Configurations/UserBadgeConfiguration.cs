using CodeLearn.Analytics.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Analytics.Configurations;

public sealed class UserBadgeConfiguration : IEntityTypeConfiguration<UserBadge>
{
    public void Configure(EntityTypeBuilder<UserBadge> builder)
    {
        builder.ToTable("user_badges");

        builder.HasKey(x => new { x.UserId, x.BadgeId });
        builder.Property(x => x.UserId).HasColumnName("user_id");
        builder.Property(x => x.BadgeId).HasColumnName("badge_id");
        builder.Property(x => x.EarnedAt).HasColumnName("earned_at").HasDefaultValueSql("NOW()").IsRequired();

        builder.HasOne(x => x.Badge)
            .WithMany(b => b.UserBadges)
            .HasForeignKey(x => x.BadgeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
