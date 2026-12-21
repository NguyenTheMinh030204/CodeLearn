using CodeLearn.Api.Modules.Bookmarks.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Api.Modules.Bookmarks.Configurations;

public sealed class UserBookmarkConfiguration : IEntityTypeConfiguration<UserBookmark>
{
    public void Configure(EntityTypeBuilder<UserBookmark> builder)
    {
        builder.ToTable("user_bookmarks", t =>
        {
            t.HasCheckConstraint(
                "ck_user_bookmarks_target_type",
                "target_type IN ('Course', 'Lesson', 'Problem')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.TargetType).HasColumnName("target_type").HasMaxLength(20).IsRequired();
        builder.Property(x => x.TargetId).HasColumnName("target_id").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()").IsRequired();

        builder.HasIndex(x => new { x.UserId, x.TargetType, x.TargetId }).IsUnique();
    }
}