using CodeLearn.CommunityChat.Entities;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.CommunityChat.Data;

public sealed record ChatUserSummary(
    Guid UserId,
    string FullName,
    string? AvatarUrl,
    string Role);

public interface ICommunityChatDbContext
{
    DbSet<CommunityChatMember> CommunityChatMembers { get; }
    DbSet<CommunityChatMessage> CommunityChatMessages { get; }
    DbSet<CommunityChatReaction> CommunityChatReactions { get; }

    Task<IReadOnlyDictionary<Guid, ChatUserSummary>> GetChatUserSummariesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken ct = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
