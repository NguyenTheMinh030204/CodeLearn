using CodeLearn.Learning.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Learning.Configurations;

public sealed class RoadmapConfiguration : IEntityTypeConfiguration<Roadmap>
{
    public void Configure(EntityTypeBuilder<Roadmap> builder)
    {
        builder.ToTable("roadmaps");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Code)
            .IsRequired()
            .HasMaxLength(32);

        builder.Property(x => x.Title)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(x => x.Description)
            .HasMaxLength(1000);

        builder.Property(x => x.IsPublished)
            .HasDefaultValue(true);

        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasIndex(x => x.IsPublished);
        builder.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class RoadmapCourseConfiguration : IEntityTypeConfiguration<RoadmapCourse>
{
    public void Configure(EntityTypeBuilder<RoadmapCourse> builder)
    {
        builder.ToTable("roadmap_courses");

        builder.HasKey(x => new { x.RoadmapId, x.CourseId });

        builder.HasOne(x => x.Roadmap)
            .WithMany(r => r.Courses)
            .HasForeignKey(x => x.RoadmapId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Course)
            .WithMany()
            .HasForeignKey(x => x.CourseId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.RoadmapId, x.OrderIndex }).IsUnique();
        builder.HasQueryFilter(x => x.Course.DeletedAt == null);
    }
}
