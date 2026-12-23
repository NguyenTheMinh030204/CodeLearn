using System.Collections.Concurrent;
using System.Security.Claims;
using CodeLearn.Shared.Presence;

namespace CodeLearn.Api.Middlewares;

public sealed class UserPresenceMiddleware(RequestDelegate next)
{
    private static readonly ConcurrentDictionary<Guid, long> LastTouchedTick = new();
    private const long ThrottleSeconds = 45;

    public async Task InvokeAsync(HttpContext context, IUserPresenceService presenceService)
    {
        var rawUserId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(rawUserId, out var userId))
        {
            var nowSec = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var last = LastTouchedTick.GetOrAdd(userId, 0);
            if (nowSec - last >= ThrottleSeconds)
            {
                LastTouchedTick[userId] = nowSec;
                await presenceService.TouchAsync(userId, context.RequestAborted);
            }
        }

        await next(context);
    }
}
