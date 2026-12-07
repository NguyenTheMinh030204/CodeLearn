using CodeLearn.Shared.Entities;

namespace CodeLearn.Learning.Entities;

// 7 danh mục môn học cố định của hệ thống theo BR-15.
public sealed class Category : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? ThumbnailUrl { get; set; }
    public int DisplayOrder { get; set; }

    public ICollection<Course> Courses { get; set; } = [];
}
