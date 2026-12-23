using CodeLearn.Api.Modules.Notes.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Api.Modules.Notes.Configurations;

public sealed class LessonNoteConfiguration : IEntityTypeConfiguration<LessonNote>
{
    public void Configure(EntityTypeBuilder<LessonNote> builder)
    {
        builder.ToTable("lesson_notes", t =>
        {
            t.HasCheckConstraint(
                "ck_lesson_notes_timestamp_non_negative",
                "timestamp_seconds IS NULL OR timestamp_seconds >= 0");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.LessonId).HasColumnName("lesson_id").IsRequired();
        builder.Property(x => x.TimestampSeconds).HasColumnName("timestamp_seconds");
        builder.Property(x => x.Content).HasColumnName("content").HasMaxLength(2000).IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()").IsRequired();

        builder.HasIndex(x => new { x.UserId, x.LessonId, x.TimestampSeconds });
        builder.HasIndex(x => new { x.UserId, x.UpdatedAt });
    }
}
