using CodeLearn.Learning.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Learning.Configurations;

public sealed class CourseReviewConfiguration : IEntityTypeConfiguration<CourseReview>
{
    public void Configure(EntityTypeBuilder<CourseReview> builder)
    {
        builder.ToTable("course_reviews", t =>
            t.HasCheckConstraint("ck_course_reviews_rating", "rating >= 1 AND rating <= 5"));

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.CourseId).HasColumnName("course_id").IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.Rating).HasColumnName("rating").IsRequired();
        builder.Property(x => x.Comment).HasColumnName("comment").HasMaxLength(1000);
        builder.Property(x => x.AdminReply).HasColumnName("admin_reply").HasMaxLength(1000);
        builder.Property(x => x.AdminRepliedAt).HasColumnName("admin_replied_at");
        builder.Property(x => x.AdminRepliedBy).HasColumnName("admin_replied_by");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(x => new { x.CourseId, x.UserId }).IsUnique();
        builder.HasQueryFilter(x => x.Course.DeletedAt == null);

        builder.HasOne(x => x.Course)
            .WithMany(c => c.Reviews)
            .HasForeignKey(x => x.CourseId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
