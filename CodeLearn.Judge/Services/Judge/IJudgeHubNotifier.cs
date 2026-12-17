using CodeLearn.Judge.DTOs.Admin;

namespace CodeLearn.Judge.Services.Judge;

public interface IJudgeHubNotifier
{
    Task NotifySubmissionGradedAsync(SubmissionGradedEvent payload, CancellationToken ct = default);
    Task NotifyContestStandingsUpdatedAsync(Guid contestId, CancellationToken ct = default);
}
