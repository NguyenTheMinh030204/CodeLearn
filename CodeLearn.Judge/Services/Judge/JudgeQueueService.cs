using System.Collections.Concurrent;
using System.Threading.Channels;
using CodeLearn.Judge.Data;
using CodeLearn.Judge.DTOs.Admin;
using CodeLearn.Judge.Entities;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace CodeLearn.Judge.Services.Judge;

public sealed class JudgeQueueService(
    IServiceScopeFactory scopeFactory,
    IJudgeHubNotifier hubNotifier,
    INotificationDispatcher notificationDispatcher,
    IOptions<Judge0Options> options,
    ILogger<JudgeQueueService> logger) : BackgroundService, IJudgeSubmissionQueue
{
    private const int QueueCapacity = 2000;
    private const int MaxJudge0RetryCount = 3;
    private static readonly TimeSpan WatchdogInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PendingRecoveryAge = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RunningStaleAge = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan MaxSubmissionAge = TimeSpan.FromMinutes(10);
    private const string GenericSystemErrorMessage = "Hệ thống chấm bài gặp sự cố tạm thời. Vui lòng thử lại sau.";

    private readonly Channel<Guid> _channel = Channel.CreateBounded<Guid>(
        new BoundedChannelOptions(QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = false
        });

    private readonly ConcurrentDictionary<Guid, byte> _enqueuedIds = new();

    public async ValueTask EnqueueAsync(Guid submissionId, CancellationToken ct = default)
    {
        if (!_enqueuedIds.TryAdd(submissionId, 0))
        {
            return;
        }

        try
        {
            await _channel.Writer.WriteAsync(submissionId, ct);
        }
        catch
        {
            _enqueuedIds.TryRemove(submissionId, out _);
            throw;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverPendingSubmissionsAsync(stoppingToken);

        var workerCount = Math.Clamp(options.Value.MaxConcurrentWorkers, 1, 16);
        var workers = Enumerable.Range(0, workerCount)
            .Select(_ => RunWorkerAsync(stoppingToken))
            .ToList();
        workers.Add(RunRecoveryWatchdogAsync(stoppingToken));

        await Task.WhenAll(workers);
    }

    private async Task RunRecoveryWatchdogAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(WatchdogInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await SweepStuckSubmissionsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Lỗi trong watchdog phục hồi bài nộp kẹt.");
            }
        }
    }

    private async Task SweepStuckSubmissionsAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IJudgeDbContext>();

        var now = DateTimeOffset.UtcNow;
        var pendingCutoff = now - PendingRecoveryAge;
        var runningCutoff = now - RunningStaleAge;
        var maxAgeCutoff = now - MaxSubmissionAge;

        var stuck = await db.Submissions
            .Where(s =>
                (s.Status == "Pending" && s.SubmittedAt <= pendingCutoff) ||
                (s.Status == "Running" && s.SubmittedAt <= runningCutoff))
            .OrderBy(s => s.SubmittedAt)
            .Take(50)
            .ToListAsync(ct);

        if (stuck.Count == 0)
        {
            return;
        }

        var toEnqueue = new List<Guid>();
        var toFail = new List<Guid>();

        foreach (var sub in stuck)
        {
            if (sub.SubmittedAt <= maxAgeCutoff)
            {
                toFail.Add(sub.Id);
                continue;
            }

            if (_enqueuedIds.ContainsKey(sub.Id))
            {
                continue;
            }

            if (sub.Status == "Running")
            {
                sub.Status = "Pending";
            }

            toEnqueue.Add(sub.Id);
        }

        if (toEnqueue.Count > 0)
        {
            await db.SaveChangesAsync(ct);
            foreach (var id in toEnqueue)
            {
                await EnqueueAsync(id, ct);
            }

            logger.LogInformation("Watchdog đã đẩy lại {Count} bài nộp bị kẹt vào hàng đợi.", toEnqueue.Count);
        }

        foreach (var failId in toFail)
        {
            await MarkSystemErrorAsync(failId, "Quá thời gian chờ xử lý chấm bài. Vui lòng nộp lại.", ct);
        }
    }

    private async Task RunWorkerAsync(CancellationToken stoppingToken)
    {
        await foreach (var submissionId in _channel.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await ProcessSubmissionAsync(submissionId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                await ResetRunningSubmissionToPendingAsync(submissionId);
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Lỗi không mong muốn khi chấm bài {SubmissionId}.", submissionId);
                await MarkSystemErrorAsync(submissionId, GenericSystemErrorMessage, CancellationToken.None);
            }
            finally
            {
                _enqueuedIds.TryRemove(submissionId, out _);
            }
        }
    }

    private async Task RecoverPendingSubmissionsAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IJudgeDbContext>();

            var unfinished = await db.Submissions
                .Where(s => s.Status == "Pending" || s.Status == "Running")
                .OrderBy(s => s.SubmittedAt)
                .ToListAsync(ct);

            if (unfinished.Count == 0)
            {
                return;
            }

            var hasReset = false;
            foreach (var sub in unfinished)
            {
                if (sub.Status == "Running")
                {
                    sub.Status = "Pending";
                    hasReset = true;
                }
            }

            if (hasReset)
            {
                await db.SaveChangesAsync(ct);
            }

            foreach (var sub in unfinished)
            {
                await EnqueueAsync(sub.Id, ct);
            }

            logger.LogInformation("Đã phục hồi {Count} bài nộp đang chờ chấm vào hàng đợi.", unfinished.Count);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Ứng dụng đang tắt giữa lúc phục hồi hàng đợi.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Không thể phục hồi các bài nộp Pending/Running khi khởi động.");
        }
    }

    private async Task ResetRunningSubmissionToPendingAsync(Guid submissionId)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IJudgeDbContext>();
            var submission = await db.Submissions.FirstOrDefaultAsync(s => s.Id == submissionId, CancellationToken.None);
            if (submission is not null && submission.Status == "Running" && submission.JudgedAt is null)
            {
                submission.Status = "Pending";
                await db.SaveChangesAsync(CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không thể đặt lại trạng thái Pending cho bài nộp {SubmissionId} khi tắt dịch vụ.", submissionId);
        }
    }

    private async Task<Judge0ExecutionResult> ExecuteWithRetryAsync(
        IJudge0Client judge0,
        Judge0ExecutionRequest request,
        Guid submissionId,
        Guid testCaseId,
        CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await judge0.ExecuteAsync(request, ct);
            }
            catch (Exception ex) when (
                attempt < MaxJudge0RetryCount &&
                !(ex is OperationCanceledException && ct.IsCancellationRequested) &&
                (ex is HttpRequestException || ex is TimeoutException || ex is TaskCanceledException))
            {
                var delaySeconds = Math.Pow(2, attempt + 1);
                logger.LogWarning(
                    ex,
                    "Judge0 lỗi tạm thời (lần thử {Attempt}/{MaxRetries}) cho bài {SubmissionId}, test {TestCaseId}. Thử lại sau {Delay}s.",
                    attempt + 1,
                    MaxJudge0RetryCount,
                    submissionId,
                    testCaseId,
                    delaySeconds);
                await Task.Delay(TimeSpan.FromSeconds(delaySeconds), ct);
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
                execResult = await ExecuteWithRetryAsync(
                    judge0,
                    new Judge0ExecutionRequest(
                        submission.Language.Judge0LanguageId,
                        effectiveSource,
                        effectiveStdin,
                        tc.ExpectedOutput,
                        submission.Problem.TimeLimitMs,
                        submission.Problem.MemoryLimitKb),
                    submissionId,
                    tc.Id,
                    ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Lỗi gọi Judge0 sau {MaxRetries} lần thử lại cho bài {SubmissionId}, test case {TestCaseId}.", MaxJudge0RetryCount, submissionId, tc.Id);
                execResult = new Judge0ExecutionResult(
                    null,
                    "System Error",
                    string.Empty,
                    null,
                    null,
                    GenericSystemErrorMessage,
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
                firstError = BuildSafeErrorMessage(tc.IsSample, execResult.Status, execResult.Stderr, execResult.Message);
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
        var isFirstSolve = false;
        IReadOnlyList<UnlockedBadgeDto> unlockedBadges = [];

        await db.SaveChangesAsync(ct);

        if (finalStatus == "Accepted")
        {
            var alreadySolved = await db.UserSolvedProblems
                .AnyAsync(x => x.UserId == submission.UserId && x.ProblemId == submission.ProblemId, ct);

            if (!alreadySolved)
            {
                var candidatePoints = submission.Problem.Scope == "Practice" && !submission.IsOvertime
                    ? GetDifficultyPoints(submission.Problem.Difficulty)
                    : 0;

                int? solveDurationSeconds = null;
                if (submission.Problem.Scope == "Practice" &&
                    !submission.IsOvertime &&
                    submission.Problem.AttemptDurationMinutes is > 0)
                {
                    var attempt = await db.ProblemAttempts
                        .AsNoTracking()
                        .FirstOrDefaultAsync(
                            a => a.UserId == submission.UserId && a.ProblemId == submission.ProblemId,
                            ct);
                    if (attempt is not null)
                    {
                        // Tính theo thời điểm nộp bài để không cộng oan độ trễ hàng đợi Judge0.
                        solveDurationSeconds = (int)Math.Max(
                            1,
                            (submission.SubmittedAt - attempt.StartedAt).TotalSeconds);
                    }
                }

                db.UserSolvedProblems.Add(new UserSolvedProblem
                {
                    UserId = submission.UserId,
                    ProblemId = submission.ProblemId,
                    FirstAcceptedSubmissionId = submission.Id,
                    IsOvertime = submission.IsOvertime,
                    PointsAwarded = candidatePoints,
                    SolveDurationSeconds = solveDurationSeconds,
                    SolvedAt = judgedAt
                });

                try
                {
                    await db.SaveChangesAsync(ct);
                    isFirstSolve = true;
                    pointsAwarded = candidatePoints;
                }
                catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                {
                    // Worker khác đã ghi nhận lần giải đúng đầu tiên cho cặp (UserId, ProblemId) này.
                    isFirstSolve = false;
                    pointsAwarded = 0;
                }
            }
        }

        if (finalStatus == "Accepted")
        {
            await db.MarkPracticeLessonsCompletedAsync(submission.UserId, submission.ProblemId, judgedAt, ct);
            unlockedBadges = await db.EvaluateAndUnlockBadgesAsync(submission.UserId, ct);
        }

        await DispatchGradingNotificationsAsync(
            submission,
            finalStatus,
            isFirstSolve,
            pointsAwarded,
            passedCount,
            testCases.Count,
            unlockedBadges,
            ct);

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

        if (submission.ContestId.HasValue)
        {
            var cache = scope.ServiceProvider.GetRequiredService<IRedisCacheService>();
            await cache.DeleteAsync(RedisCacheKeys.ContestStandings(submission.ContestId.Value));
            await NotifyContestStandingsSafeAsync(submission.ContestId.Value, ct);
        }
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

    private async Task DispatchGradingNotificationsAsync(
        Submission submission,
        string finalStatus,
        bool isFirstSolve,
        int pointsAwarded,
        int passedCount,
        int totalTestCases,
        IReadOnlyList<UnlockedBadgeDto> unlockedBadges,
        CancellationToken ct)
    {
        var messages = new List<NotificationMessage>();
        var problemLabel = $"{submission.Problem.Code} - {submission.Problem.Title}";
        var submissionLink = $"/app/submissions/{submission.Id}";

        if (finalStatus == "Accepted" && isFirstSolve)
        {
            var summary = pointsAwarded > 0
                ? $"Chúc mừng! Bài nộp của bạn vượt qua toàn bộ {totalTestCases}/{totalTestCases} test case và được cộng +{pointsAwarded} điểm."
                : $"Chúc mừng! Bài nộp của bạn đã vượt qua toàn bộ {totalTestCases}/{totalTestCases} test case.";

            messages.Add(new NotificationMessage(
                submission.UserId,
                NotificationCategories.Exercise,
                $"Bài tập {problemLabel} đã đạt Accepted",
                summary,
                submissionLink));
        }
        else if (finalStatus is not "Accepted" and not "System Error")
        {
            messages.Add(new NotificationMessage(
                submission.UserId,
                NotificationCategories.Exercise,
                $"Bài tập {problemLabel} có kết quả {finalStatus}",
                $"Bài nộp đạt {passedCount}/{totalTestCases} test case. Hãy kiểm tra lại chi tiết kết quả và các trường hợp biên rồi thử nộp lại.",
                submissionLink));
        }

        foreach (var badge in unlockedBadges)
        {
            messages.Add(new NotificationMessage(
                submission.UserId,
                NotificationCategories.Achievement,
                $"Mở khóa huy hiệu: {badge.Name}",
                $"Chúc mừng bạn đã đạt được huy hiệu \"{badge.Name}\" ({badge.Code}). Xem chi tiết tại trang Thành tích.",
                "/app/achievements"));
        }

        if (messages.Count > 0)
        {
            await notificationDispatcher.DispatchManyAsync(messages, ct);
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

    private async Task NotifyContestStandingsSafeAsync(Guid contestId, CancellationToken ct)
    {
        try
        {
            await hubNotifier.NotifyContestStandingsUpdatedAsync(contestId, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không thể gửi SignalR cập nhật bảng xếp hạng kỳ thi {ContestId}.", contestId);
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

    // Theo BR-18: không trả stderr hoặc thông báo lỗi từ test ẩn ra cho học viên.
    internal static string? BuildSafeErrorMessage(
        bool isSample,
        string status,
        string? stderr,
        string? message)
    {
        if (isSample)
        {
            return stderr ?? message;
        }

        return status switch
        {
            "Time Limit Exceeded" => "Vượt quá giới hạn thời gian tại test case ẩn.",
            "Memory Limit Exceeded" => "Vượt quá giới hạn bộ nhớ tại test case ẩn.",
            "System Error" => GenericSystemErrorMessage,
            "Wrong Answer" => null,
            _ => "Lỗi thực thi tại test case ẩn."
        };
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
