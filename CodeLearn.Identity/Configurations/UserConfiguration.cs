using CodeLearn.Identity.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Identity.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", t =>
        {
            t.HasCheckConstraint("ck_users_role", "role IN ('Admin', 'Client')");
            t.HasCheckConstraint("ck_users_gender", "gender IS NULL OR gender IN ('Male', 'Female', 'Other')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.Code).HasColumnName("code").HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();

        builder.Property(x => x.Role).HasColumnName("role").HasMaxLength(20).HasDefaultValue("Client").IsRequired();

        builder.Property(x => x.Email).HasColumnName("email").HasMaxLength(256).IsRequired();
        builder.HasIndex(x => x.Email).IsUnique();

        builder.Property(x => x.PasswordHash).HasColumnName("password_hash").IsRequired();
        builder.Property(x => x.FullName).HasColumnName("full_name").HasMaxLength(150).IsRequired();
        builder.Property(x => x.PhoneNumber).HasColumnName("phone_number").HasMaxLength(20);
        builder.HasIndex(x=>x.PhoneNumber).IsUnique().HasFilter("phone_number IS NOT NULL");
        builder.Property(x => x.Gender).HasColumnName("gender").HasMaxLength(20);
        builder.Property(x => x.DateOfBirth).HasColumnName("date_of_birth");
        builder.Property(x => x.AvatarUrl).HasColumnName("avatar_url");
        builder.Property(x => x.Bio).HasColumnName("bio");

        builder.Property(x => x.IsLocked).HasColumnName("is_locked").HasDefaultValue(false).IsRequired();
        builder.Property(x => x.LockedReason).HasColumnName("locked_reason");

        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql("NOW()").IsRequired();
        builder.Property<uint>("xmin").IsRowVersion();
    }
}
