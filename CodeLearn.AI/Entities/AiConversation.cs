using CodeLearn.Shared.Entities;

namespace CodeLearn.AI.Entities;

public sealed class AiConversation : BaseEntity, IAuditableEntity
{
    public Guid UserId { get; set; }
    public string Mode { get; set; } = "Tutor";
    public string Title { get; set; } = string.Empty;
    public Guid? CourseId { get; set; }
    public Guid? LessonId { get; set; }
    public Guid? ProblemId { get; set; }
    public Guid? LanguageId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<AiMessage> Messages { get; set; } = [];
}
