using CodeLearn.Judge.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.Judge.Configurations;

public sealed class ProblemLanguageConfiguration : IEntityTypeConfiguration<ProblemLanguage>
{
    public void Configure(EntityTypeBuilder<ProblemLanguage> builder)
    {
        builder.ToTable("problem_languages");

        builder.HasKey(x => new { x.ProblemId, x.LanguageId });
        builder.Property(x => x.ProblemId).HasColumnName("problem_id");
        builder.Property(x => x.LanguageId).HasColumnName("language_id");
        builder.Property(x => x.StarterCode).HasColumnName("starter_code");

        builder.HasOne(x => x.Problem)
            .WithMany(p => p.ProblemLanguages)
            .HasForeignKey(x => x.ProblemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Language)
            .WithMany(l => l.ProblemLanguages)
            .HasForeignKey(x => x.LanguageId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
