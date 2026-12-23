using CodeLearn.Shared.Entities;

namespace CodeLearn.Api.Modules.Notes.Entities;

// Ghi chú của người dùng gắn với bài học và mốc thời gian video (tính bằng giây).
public sealed class LessonNote : BaseEntity, IAuditableEntity
{
    public Guid UserId { get; set; }
    public Guid LessonId { get; set; }
    public int? TimestampSeconds { get; set; }
    public string Content { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
