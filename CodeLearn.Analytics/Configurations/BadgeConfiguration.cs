using CodeLearn.Analytics.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Analytics.Configurations;

public sealed class BadgeConfiguration : IEntityTypeConfiguration<Badge>
{
    public void Configure(EntityTypeBuilder<Badge> builder)
    {
        builder.ToTable("badges", t =>
        {
            t.HasCheckConstraint(
                "ck_badges_criteria_type",
                "criteria_type IN ('SolvedCount', 'TotalPoints', 'LessonsCompleted', 'CoursesCompleted')");
            t.HasCheckConstraint("ck_badges_criteria_threshold", "criteria_threshold > 0");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.Code).HasColumnName("code").HasMaxLength(50).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();

        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
        builder.Property(x => x.Description).HasColumnName("description").IsRequired();
        builder.Property(x => x.IconUrl).HasColumnName("icon_url");
        builder.Property(x => x.CriteriaType).HasColumnName("criteria_type").HasMaxLength(40).IsRequired();
        builder.Property(x => x.CriteriaThreshold).HasColumnName("criteria_threshold").IsRequired();
    }
}
