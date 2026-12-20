using System.Security.Claims;
using CodeLearn.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Api.Modules.Judge.Hubs;

[Authorize]
public sealed class JudgeHub(CodeLearnDbContext db) : Hub
{
    public static string GetGroupName(Guid submissionId) => $"submission:{submissionId}";
    public static string GetContestGroupName(Guid contestId) => $"contest:{contestId}";

    public async Task JoinContestGroup(string contestId)
    {
        if (!Guid.TryParse(contestId, out var parsedId))
        {
            throw new HubException("Mã kỳ thi không hợp lệ.");
        }

        var isAdmin = Context.User?.IsInRole("Admin") == true;
        if (!isAdmin)
        {
            var isPublishedContest = await db.Contests
                .AsNoTracking()
                .AnyAsync(c => c.Id == parsedId && c.IsPublished);

            if (!isPublishedContest)
            {
                throw new HubException("Không tìm thấy kỳ thi hoặc bạn không có quyền theo dõi.");
            }
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GetContestGroupName(parsedId));
    }

    public async Task LeaveContestGroup(string contestId)
    {
        if (Guid.TryParse(contestId, out var parsedId))
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GetContestGroupName(parsedId));
        }
    }

    public async Task JoinSubmissionGroup(string submissionId)
    {
        if (!Guid.TryParse(submissionId, out var parsedId))
        {
            throw new HubException("Mã bài nộp không hợp lệ.");
        }

        var userIdRaw = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdRaw, out var currentUserId))
        {
            throw new HubException("Không xác định được danh tính người dùng.");
        }

        var isAdmin = Context.User?.IsInRole("Admin") == true;
        if (!isAdmin)
        {
            var isOwner = await db.Submissions
                .AsNoTracking()
                .AnyAsync(s => s.Id == parsedId && s.UserId == currentUserId);

            if (!isOwner)
            {
                throw new HubException("Bạn không có quyền theo dõi bài nộp này.");
            }
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GetGroupName(parsedId));
    }
}
