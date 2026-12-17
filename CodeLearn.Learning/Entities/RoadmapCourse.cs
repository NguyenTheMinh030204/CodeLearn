namespace CodeLearn.Learning.Entities;

public class RoadmapCourse
{
    public Guid RoadmapId { get; set; }
    public Guid CourseId { get; set; }
    public int OrderIndex { get; set; }

    public Roadmap Roadmap { get; set; } = null!;
    public Course Course { get; set; } = null!;
}
