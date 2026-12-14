using CodeLearn.Analytics.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Analytics.Configurations;

public class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ActorEmail)
            .HasMaxLength(256);

        builder.Property(x => x.Action)
            .IsRequired()
            .HasMaxLength(120);

        builder.Property(x => x.TargetType)
            .HasMaxLength(80);

        builder.Property(x => x.TargetId)
            .HasMaxLength(120);

        builder.Property(x => x.HttpMethod)
            .IsRequired()
            .HasMaxLength(16);

        builder.Property(x => x.Path)
            .IsRequired()
            .HasMaxLength(512);

        builder.Property(x => x.Status)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property(x => x.IpAddress)
            .HasMaxLength(64);

        builder.Property(x => x.TraceId)
            .HasMaxLength(128);

        builder.Property(x => x.DetailsJson)
            .HasColumnType("jsonb");

        builder.HasIndex(x => x.CreatedAt);
        builder.HasIndex(x => x.Action);
        builder.HasIndex(x => x.ActorUserId);
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => new { x.TargetType, x.TargetId });
    }
}
