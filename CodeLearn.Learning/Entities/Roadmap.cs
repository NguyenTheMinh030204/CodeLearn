using CodeLearn.Shared.Entities;

namespace CodeLearn.Learning.Entities;

public class Roadmap : BaseEntity, IAuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsPublished { get; set; } = true;
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<RoadmapCourse> Courses { get; set; } = new List<RoadmapCourse>();
}
