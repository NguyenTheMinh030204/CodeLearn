using CodeLearn.Learning.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Learning.Configurations;

public sealed class EnrollmentConfiguration : IEntityTypeConfiguration<Enrollment>
{
    public void Configure(EntityTypeBuilder<Enrollment> builder)
    {
        builder.ToTable("enrollments");

        builder.HasKey(x => new { x.UserId, x.CourseId });
        builder.Property(x => x.UserId).HasColumnName("user_id");
        builder.Property(x => x.CourseId).HasColumnName("course_id");
        builder.Property(x => x.EnrolledAt).HasColumnName("enrolled_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.CompletedAt).HasColumnName("completed_at");

        builder.HasOne(x => x.Course)
            .WithMany(c => c.Enrollments)
            .HasForeignKey(x => x.CourseId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasQueryFilter(x => x.Course.DeletedAt == null);
    }
}
