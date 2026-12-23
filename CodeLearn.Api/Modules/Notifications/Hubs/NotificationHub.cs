using System.Security.Claims;
using CodeLearn.Shared.Presence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CodeLearn.Api.Modules.Notifications.Hubs;

[Authorize]
public sealed class NotificationHub(IUserPresenceService presenceService) : Hub
{
    public const string AdminGroupName = "role:admin";
    public static string GetUserGroupName(Guid userId) => $"user:{userId:N}";

    public override async Task OnConnectedAsync()
    {
        var userIdRaw = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(userIdRaw, out var userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, GetUserGroupName(userId));
            if (Context.User?.IsInRole("Admin") == true)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, AdminGroupName);
            }

            await presenceService.MarkConnectedAsync(userId, Context.ConnectionId);
            var onlineCount = await presenceService.GetOnlineCountAsync();
            await Clients.Group(AdminGroupName).SendAsync("UserPresenceChanged", new
            {
                userId,
                isOnline = true,
                lastActiveAt = DateTimeOffset.UtcNow,
                onlineCount
            });
        }

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userIdRaw = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(userIdRaw, out var userId))
        {
            await presenceService.MarkDisconnectedAsync(userId, Context.ConnectionId);
            var presenceMap = await presenceService.GetPresenceAsync([userId]);
            var onlineCount = await presenceService.GetOnlineCountAsync();
            presenceMap.TryGetValue(userId, out var info);

            await Clients.Group(AdminGroupName).SendAsync("UserPresenceChanged", new
            {
                userId,
                isOnline = info?.IsOnline ?? false,
                lastActiveAt = info?.LastActiveAt ?? DateTimeOffset.UtcNow,
                onlineCount
            });
        }

        await base.OnDisconnectedAsync(exception);
    }
}
