using System.Threading.Channels;
using CodeLearn.Judge.Data;
using CodeLearn.Judge.DTOs.Admin;
using CodeLearn.Judge.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CodeLearn.Judge.Services.Judge;

public sealed class JudgeQueueService(
    IServiceScopeFactory scopeFactory,
    IJudgeHubNotifier hubNotifier,
    ILogger<JudgeQueueService> logger) : BackgroundService, IJudgeSubmissionQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(
        new UnboundedChannelOptions { SingleReader = true });

    public ValueTask EnqueueAsync(Guid submissionId, CancellationToken ct = default)
        => _channel.Writer.WriteAsync(submissionId, ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var submissionId in _channel.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await ProcessSubmissionAsync(submissionId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Lỗi không mong muốn khi chấm bài {SubmissionId}.", submissionId);
                await MarkSystemErrorAsync(submissionId, ex.Message, CancellationToken.None);
            }
        }
    }

    private async Task ProcessSubmissionAsync(Guid submissionId, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IJudgeDbContext>();
        var judge0 = scope.ServiceProvider.GetRequiredService<IJudge0Client>();

        var submission = await db.Submissions
            .Include(s => s.Problem)
            .Include(s => s.Language)
            .FirstOrDefaultAsync(s => s.Id == submissionId, ct);

        if (submission is null)
        {
            return;
        }

        submission.Status = "Running";
        await db.SaveChangesAsync(ct);

        var testCases = await db.TestCases
            .Where(t => t.ProblemId == submission.ProblemId)
            .OrderBy(t => t.OrderIndex)
            .ToListAsync(ct);

        if (testCases.Count == 0)
        {
            submission.Status = "System Error";
            submission.ErrorMessage = "Bài tập chưa được cấu hình bộ kiểm thử.";
            submission.JudgedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            await NotifySafeAsync(new SubmissionGradedEvent(
                submission.Id,
                submission.Code,
                submission.Status,
                null,
                null,
                0,
                0,
                0,
                submission.IsOvertime,
                [],
                submission.JudgedAt.Value), ct);
            return;
        }

        var results = new List<SubmissionTestResult>(testCases.Count);
        var maxTimeMs = 0;
        var maxMemoryKb = 0;
        string? compileOutput = null;
        string? firstError = null;
        var passedCount = 0;

        foreach (var tc in testCases)
        {
            var (effectiveSource, effectiveStdin) = PrepareSourceAndStdin(
                submission.Problem,
                submission.SourceCode,
                tc.Input);

            Judge0ExecutionResult execResult;
            try
            {
                execResult = await judge0.ExecuteAsync(
                    new Judge0ExecutionRequest(
                        submission.Language.Judge0LanguageId,
                        effectiveSource,
                        effectiveStdin,
                        tc.ExpectedOutput,
                        submission.Problem.TimeLimitMs,
                        submission.Problem.MemoryLimitKb),
                    ct);
            }
            catch (Exception ex)
            {
                execResult = new Judge0ExecutionResult(
                    null,
                    "System Error",
                    string.Empty,
                    ex.Message,
                    null,
                    ex.Message,
                    0,
                    0);
            }

            maxTimeMs = Math.Max(maxTimeMs, execResult.ExecutionTimeMs);
            maxMemoryKb = Math.Max(maxMemoryKb, execResult.MemoryUsedKb);
            compileOutput ??= execResult.CompileOutput;

            if (execResult.Status == "Accepted")
            {
                passedCount++;
            }
            else if (firstError is null)
            {
                firstError = execResult.Stderr ?? execResult.Message;
            }

            results.Add(new SubmissionTestResult
            {
                SubmissionId = submission.Id,
                TestCaseId = tc.Id,
                Judge0Token = execResult.Token,
                Status = execResult.Status,
                ExecutionTimeMs = execResult.ExecutionTimeMs,
                MemoryUsedKb = execResult.MemoryUsedKb,
                ActualOutput = execResult.Stdout,
                Stderr = execResult.Stderr
            });

            if (execResult.Status == "Compilation Error")
            {
                break;
            }
        }

        await db.SubmissionTestResults.AddRangeAsync(results, ct);

        var finalStatus = DetermineOverallStatus(results);
        var judgedAt = DateTimeOffset.UtcNow;

        submission.Status = finalStatus;
        submission.ExecutionTimeMs = finalStatus == "Compilation Error" ? null : maxTimeMs;
        submission.MemoryUsedKb = finalStatus == "Compilation Error" ? null : maxMemoryKb;
        submission.CompileOutput = compileOutput;
        submission.ErrorMessage = finalStatus == "Accepted"
            ? null
            : firstError ?? (finalStatus == "Wrong Answer"
                ? $"Đạt {passedCount}/{testCases.Count} test case."
                : null);
        submission.JudgedAt = judgedAt;

        var pointsAwarded = 0;
        IReadOnlyList<UnlockedBadgeDto> unlockedBadges = [];

        if (finalStatus == "Accepted")
        {
            var alreadySolved = await db.UserSolvedProblems
                .AnyAsync(x => x.UserId == submission.UserId && x.ProblemId == submission.ProblemId, ct);

            if (!alreadySolved)
            {
                pointsAwarded = submission.Problem.LessonId is null && !submission.IsOvertime
                    ? GetDifficultyPoints(submission.Problem.Difficulty)
                    : 0;

                db.UserSolvedProblems.Add(new UserSolvedProblem
                {
                    UserId = submission.UserId,
                    ProblemId = submission.ProblemId,
                    FirstAcceptedSubmissionId = submission.Id,
                    IsOvertime = submission.IsOvertime,
                    PointsAwarded = pointsAwarded,
                    SolvedAt = judgedAt
                });
            }
        }

        await db.SaveChangesAsync(ct);

        if (finalStatus == "Accepted")
        {
            await db.MarkPracticeLessonsCompletedAsync(submission.UserId, submission.ProblemId, judgedAt, ct);
            unlockedBadges = await db.EvaluateAndUnlockBadgesAsync(submission.UserId, ct);
        }

        await NotifySafeAsync(new SubmissionGradedEvent(
            submission.Id,
            submission.Code,
            submission.Status,
            submission.ExecutionTimeMs,
            submission.MemoryUsedKb,
            passedCount,
            testCases.Count,
            pointsAwarded,
            submission.IsOvertime,
            unlockedBadges,
            judgedAt), ct);
    }

    private async Task MarkSystemErrorAsync(Guid submissionId, string errorMessage, CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IJudgeDbContext>();
            var submission = await db.Submissions.FirstOrDefaultAsync(s => s.Id == submissionId, ct);
            if (submission is null)
            {
                return;
            }

            var judgedAt = DateTimeOffset.UtcNow;
            submission.Status = "System Error";
            submission.ErrorMessage = errorMessage;
            submission.JudgedAt = judgedAt;
            await db.SaveChangesAsync(ct);

            await NotifySafeAsync(new SubmissionGradedEvent(
                submission.Id,
                submission.Code,
                "System Error",
                null,
                null,
                0,
                0,
                0,
                submission.IsOvertime,
                [],
                judgedAt), ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Không thể cập nhật trạng thái System Error cho bài nộp {SubmissionId}.", submissionId);
        }
    }

    private async Task NotifySafeAsync(SubmissionGradedEvent payload, CancellationToken ct)
    {
        try
        {
            await hubNotifier.NotifySubmissionGradedAsync(payload, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không thể gửi SignalR thông báo kết quả cho bài nộp {SubmissionId}.", payload.SubmissionId);
        }
    }

    public static (string SourceCode, string Stdin) PrepareSourceAndStdin(
        Problem problem,
        string sourceCode,
        string testInput)
    {
        if (!string.Equals(problem.ProblemType, "DatabaseSQL", StringComparison.OrdinalIgnoreCase))
        {
            return (sourceCode, testInput);
        }

        var parts = new List<string>(3);
        if (!string.IsNullOrWhiteSpace(problem.SqlInitScript))
        {
            parts.Add(problem.SqlInitScript.Trim());
        }
        if (!string.IsNullOrWhiteSpace(testInput))
        {
            parts.Add(testInput.Trim());
        }
        parts.Add(sourceCode.Trim());

        return (string.Join("\n", parts), string.Empty);
    }

    private static string DetermineOverallStatus(IReadOnlyList<SubmissionTestResult> results)
    {
        if (results.Any(r => r.Status == "Compilation Error")) return "Compilation Error";
        if (results.Any(r => r.Status == "System Error")) return "System Error";
        if (results.Any(r => r.Status == "Memory Limit Exceeded")) return "Memory Limit Exceeded";
        if (results.Any(r => r.Status == "Time Limit Exceeded")) return "Time Limit Exceeded";
        if (results.Any(r => r.Status == "Runtime Error")) return "Runtime Error";
        if (results.Any(r => r.Status == "Wrong Answer")) return "Wrong Answer";
        return "Accepted";
    }

    private static int GetDifficultyPoints(string difficulty) => difficulty switch
    {
        "Easy" => 10,
        "Medium" => 20,
        "Hard" => 30,
        _ => 10
    };
}
