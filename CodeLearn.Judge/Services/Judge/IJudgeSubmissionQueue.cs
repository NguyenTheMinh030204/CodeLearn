namespace CodeLearn.Judge.Services.Judge;

public interface IJudgeSubmissionQueue
{
    ValueTask EnqueueAsync(Guid submissionId, CancellationToken ct = default);
}
