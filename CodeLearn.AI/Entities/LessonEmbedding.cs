using CodeLearn.Shared.Entities;
using Pgvector;

namespace CodeLearn.AI.Entities;

// Lưu từng đoạn nội dung bài học kèm vector 768 chiều để truy vấn RAG qua pgvector.
public sealed class LessonEmbedding : BaseEntity
{
    public Guid LessonId { get; set; }
    public int ChunkIndex { get; set; }
    public string ChunkContent { get; set; } = string.Empty;
    public Vector Embedding { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
}
