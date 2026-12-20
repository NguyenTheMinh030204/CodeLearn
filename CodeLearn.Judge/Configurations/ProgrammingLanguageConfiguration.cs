using CodeLearn.Judge.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Judge.Configurations;

public sealed class ProgrammingLanguageConfiguration : IEntityTypeConfiguration<ProgrammingLanguage>
{
    public void Configure(EntityTypeBuilder<ProgrammingLanguage> builder)
    {
        builder.ToTable("programming_languages");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.Code).HasColumnName("code").HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();

        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
        builder.Property(x => x.Judge0LanguageId).HasColumnName("judge0_language_id").IsRequired();
        // Các ngôn ngữ FrontendUI dùng judge0_language_id = 0 nên chỉ ép unique với ngôn ngữ chấm qua Judge0 (> 0).
        builder.HasIndex(x => x.Judge0LanguageId).IsUnique().HasFilter("judge0_language_id > 0");
        builder.Property(x => x.MonacoLanguage).HasColumnName("monaco_language").HasMaxLength(50).IsRequired();
        builder.Property(x => x.DefaultTemplate).HasColumnName("default_template").IsRequired();
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasDefaultValue(true).IsRequired();
    }
}
