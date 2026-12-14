using CodeLearn.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CodeLearn.Api.Modules.Audit.Services;

public sealed class AuditRetentionOptions
{
    public int RetentionDays { get; set; } = 90;
    public int CleanupIntervalHours { get; set; } = 24;
    public int BatchSize { get; set; } = 1000;
}

public sealed class AuditLogCleanupService(
    IServiceScopeFactory scopeFactory,
    IOptions<AuditRetentionOptions> options,
    ILogger<AuditLogCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan StartupDelay = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartupDelay, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        await CleanupExpiredLogsAsync(stoppingToken);

        var intervalHours = Math.Max(1, options.Value.CleanupIntervalHours);
        using var timer = new PeriodicTimer(TimeSpan.FromHours(intervalHours));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await CleanupExpiredLogsAsync(stoppingToken);
        }
    }

    private async Task CleanupExpiredLogsAsync(CancellationToken ct)
    {
        var retentionDays = Math.Max(1, options.Value.RetentionDays);
        var batchSize = Math.Clamp(options.Value.BatchSize, 100, 10000);
        var cutoff = DateTimeOffset.UtcNow.AddDays(-retentionDays);

        try
        {
            var totalDeleted = 0;
            while (!ct.IsCancellationRequested)
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<CodeLearnDbContext>();

                var deleted = await db.AuditLogs
                    .Where(x => x.CreatedAt < cutoff)
                    .OrderBy(x => x.CreatedAt)
                    .Take(batchSize)
                    .ExecuteDeleteAsync(ct);

                totalDeleted += deleted;
                if (deleted < batchSize)
                {
                    break;
                }
            }

            if (totalDeleted > 0)
            {
                logger.LogInformation(
                    "Đã dọn {Count} bản ghi audit_logs cũ hơn {Days} ngày.",
                    totalDeleted,
                    retentionDays);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Ignore graceful shutdown cancellation.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Lỗi khi dọn dẹp audit_logs định kỳ.");
        }
    }
}
