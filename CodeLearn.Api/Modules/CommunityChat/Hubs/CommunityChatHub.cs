using System.Security.Claims;
using CodeLearn.Api.Data;
using CodeLearn.Shared.Presence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Api.Modules.CommunityChat.Hubs;

[Authorize]
public sealed class CommunityChatHub(
    CodeLearnDbContext db,
    IUserPresenceService presenceService) : Hub
{
    public const string GlobalRoomGroup = "community:global";
    public static string GetUserGroupName(Guid userId) => $"user:{userId:N}";

    public override async Task OnConnectedAsync()
    {
        var userIdRaw = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(userIdRaw, out var userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, GetUserGroupName(userId));
            await presenceService.MarkConnectedAsync(userId, Context.ConnectionId);

            var isAdmin = Context.User?.IsInRole("Admin") == true;
            var hasJoined = isAdmin || await db.CommunityChatMembers
                .AsNoTracking()
                .AnyAsync(m => m.UserId == userId);

            if (hasJoined)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, GlobalRoomGroup);
            }
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userIdRaw = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(userIdRaw, out var userId))
        {
            await presenceService.MarkDisconnectedAsync(userId, Context.ConnectionId);
        }

        await base.OnDisconnectedAsync(exception);
    }

    public async Task JoinCommunityRoom()
    {
        var userIdRaw = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdRaw, out var userId)) return;

        var isAdmin = Context.User?.IsInRole("Admin") == true;
        var hasJoined = isAdmin || await db.CommunityChatMembers
            .AsNoTracking()
            .AnyAsync(m => m.UserId == userId);

        if (hasJoined)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, GlobalRoomGroup);
        }
    }
}
