namespace CodeLearn.Shared.Notifications;

public sealed record NotificationMessage(
    Guid UserId,
    string Category,
    string Title,
    string Summary,
    string? LinkUrl = null);

public interface INotificationDispatcher
{
    Task DispatchAsync(NotificationMessage message, CancellationToken ct = default);
    Task DispatchManyAsync(IEnumerable<NotificationMessage> messages, CancellationToken ct = default);
}
