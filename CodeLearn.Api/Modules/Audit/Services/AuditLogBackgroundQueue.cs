using System.Threading.Channels;
using CodeLearn.Analytics.Entities;
using CodeLearn.Api.Data;

namespace CodeLearn.Api.Modules.Audit.Services;

public interface IAuditLogQueue
{
    void Enqueue(AuditLog entry);
}

public sealed class AuditLogBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<AuditLogBackgroundService> logger) : BackgroundService, IAuditLogQueue
{
    private const int QueueCapacity = 2000;

    private readonly Channel<AuditLog> _channel = Channel.CreateBounded<AuditLog>(
        new BoundedChannelOptions(QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });

    public void Enqueue(AuditLog entry)
    {
        _channel.Writer.TryWrite(entry);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var entry in _channel.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<CodeLearnDbContext>();
                db.AuditLogs.Add(entry);
                await db.SaveChangesAsync(CancellationToken.None);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Không thể lưu AuditLog nền cho {Method} {Path}", entry.HttpMethod, entry.Path);
            }
        }
    }
}
