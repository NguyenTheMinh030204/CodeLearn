using CodeLearn.Judge.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Judge.Configurations;

public sealed class CategoryLanguageConfiguration : IEntityTypeConfiguration<CategoryLanguage>
{
    public void Configure(EntityTypeBuilder<CategoryLanguage> builder)
    {
        builder.ToTable("category_languages");

        builder.HasKey(x => new { x.CategoryId, x.LanguageId });
        builder.Property(x => x.CategoryId).HasColumnName("category_id");
        builder.Property(x => x.LanguageId).HasColumnName("language_id");

        builder.HasOne(x => x.Language)
            .WithMany(l => l.CategoryLanguages)
            .HasForeignKey(x => x.LanguageId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
