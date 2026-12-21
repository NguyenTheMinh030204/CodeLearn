
using CodeLearn.Shared.Entities;
namespace CodeLearn.Api.Modules.Bookmarks.Entities;

public sealed class UserBookmark : BaseEntity
{
    public Guid UserId { get; set; }
    public string TargetType { get; set; } = string.Empty;
    public Guid TargetId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

}