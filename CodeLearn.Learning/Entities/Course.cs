using CodeLearn.Shared.Entities;

namespace CodeLearn.Learning.Entities;

// Khóa học thuộc 1 danh mục cố định, có hỗ trợ xóa mềm qua DeletedAt.
public sealed class Course : BaseEntity, IAuditableEntity
{
    public Guid CategoryId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? ThumbnailUrl { get; set; }
    public string Level { get; set; } = "Beginner";
    public bool IsPublished { get; set; } = true;
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }

    public Category Category { get; set; } = null!;
    public ICollection<Chapter> Chapters { get; set; } = [];
    public ICollection<Enrollment> Enrollments { get; set; } = [];
    public ICollection<CourseReview> Reviews { get; set; } = [];
}
