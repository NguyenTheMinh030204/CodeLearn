using CodeLearn.Api.Modules.Judge.Hubs;
using CodeLearn.Judge.DTOs.Admin;
using CodeLearn.Judge.Services.Judge;
using Microsoft.AspNetCore.SignalR;

namespace CodeLearn.Api.Modules.Judge.Services;

public sealed class SignalRJudgeHubNotifier(IHubContext<JudgeHub> hubContext) : IJudgeHubNotifier
{
    public Task NotifySubmissionGradedAsync(SubmissionGradedEvent payload, CancellationToken ct = default)
        => hubContext.Clients
            .Group(JudgeHub.GetGroupName(payload.SubmissionId))
            .SendAsync("SubmissionGraded", payload, ct);

    public Task NotifyContestStandingsUpdatedAsync(Guid contestId, CancellationToken ct = default)
        => hubContext.Clients
            .Group(JudgeHub.GetContestGroupName(contestId))
            .SendAsync("ContestStandingsUpdated", new { contestId }, ct);
}
