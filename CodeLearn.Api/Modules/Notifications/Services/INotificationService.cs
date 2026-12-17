using CodeLearn.Api.Modules.Notifications.DTOs;
using CodeLearn.Shared.Models;

namespace CodeLearn.Api.Modules.Notifications.Services;

public interface INotificationService
{
    Task<NotificationListResponse> GetMyNotificationsAsync(
        Guid userId,
        NotificationFilterQuery query,
        CancellationToken ct = default);

    Task<UnreadCountResponse> GetUnreadCountAsync(Guid userId, CancellationToken ct = default);
    Task MarkAsReadAsync(Guid userId, Guid notificationId, CancellationToken ct = default);
    Task MarkAsUnreadAsync(Guid userId, Guid notificationId, CancellationToken ct = default);
    Task MarkAllAsReadAsync(Guid userId, CancellationToken ct = default);
    Task DeleteAsync(Guid userId, Guid notificationId, CancellationToken ct = default);

    Task<AdminBroadcastNotificationResponse> BroadcastAsync(
        AdminBroadcastNotificationRequest request,
        CancellationToken ct = default);

    Task<PaginatedResult<AdminNotificationItemDto>> GetAdminNotificationsAsync(
        AdminNotificationFilterQuery query,
        CancellationToken ct = default);

    Task DeleteAdminNotificationAsync(Guid notificationId, CancellationToken ct = default);
}
