using CodeLearn.Learning.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Learning.Configurations;

public sealed class CourseConfiguration : IEntityTypeConfiguration<Course>
{
    public void Configure(EntityTypeBuilder<Course> builder)
    {
        builder.ToTable("courses");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.CategoryId).HasColumnName("category_id").IsRequired();
        builder.Property(x => x.Code).HasColumnName("code").HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique().HasFilter("deleted_at IS NULL");

        builder.Property(x => x.Title).HasColumnName("title").HasMaxLength(255).IsRequired();
        builder.Property(x => x.Slug).HasColumnName("slug").HasMaxLength(255).IsRequired();
        builder.HasIndex(x => x.Slug).IsUnique().HasFilter("deleted_at IS NULL");

        builder.Property(x => x.Description).HasColumnName("description");
        builder.Property(x => x.ThumbnailUrl).HasColumnName("thumbnail_url");
        builder.Property(x => x.Level).HasColumnName("level").HasMaxLength(30).HasDefaultValue("Beginner").IsRequired();
        builder.Property(x => x.IsPublished).HasColumnName("is_published").HasDefaultValue(true).IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasQueryFilter(x => x.DeletedAt == null);
        builder.HasIndex(x => new { x.IsPublished, x.DeletedAt });

        // Restrict để tránh xóa nhầm danh mục khi vẫn còn khóa học.
        builder.HasOne(x => x.Category)
            .WithMany(c => c.Courses)
            .HasForeignKey(x => x.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
