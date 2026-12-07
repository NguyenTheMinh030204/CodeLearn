using CodeLearn.AI.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodeLearn.AI.Configurations;

public sealed class LessonEmbeddingConfiguration : IEntityTypeConfiguration<LessonEmbedding>
{
    public void Configure(EntityTypeBuilder<LessonEmbedding> builder)
    {
        builder.ToTable("lesson_embeddings", t =>
        {
            t.HasCheckConstraint("ck_lesson_embeddings_chunk_index", "chunk_index >= 0");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");

        builder.Property(x => x.LessonId).HasColumnName("lesson_id").IsRequired();
        builder.Property(x => x.ChunkIndex).HasColumnName("chunk_index").IsRequired();
        builder.Property(x => x.ChunkContent).HasColumnName("chunk_content").IsRequired();
        builder.Property(x => x.Embedding).HasColumnName("embedding").HasColumnType("vector(768)").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("NOW()").IsRequired();

        builder.HasIndex(x => new { x.LessonId, x.ChunkIndex }).IsUnique();

        // Đánh HNSW index ngay từ đầu để tìm kiếm cosine similarity cho RAG nhanh hơn.
        builder.HasIndex(x => x.Embedding)
            .HasMethod("hnsw")
            .HasOperators("vector_cosine_ops");
    }
}
