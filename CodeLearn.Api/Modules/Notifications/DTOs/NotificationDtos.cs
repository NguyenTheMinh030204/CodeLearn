namespace CodeLearn.Api.Modules.Notifications.DTOs;

public sealed record NotificationDto(
    Guid Id,
    string Category,
    string Title,
    string Summary,
    string? To,
    bool IsRead,
    DateTimeOffset? ReadAt,
    DateTimeOffset CreatedAt);

public sealed record NotificationListResponse(
    IReadOnlyList<NotificationDto> Items,
    int UnreadCount,
    int TotalCount);

public sealed record UnreadCountResponse(int UnreadCount);

public sealed record NotificationFilterQuery(
    string? Category = null,
    bool? IsRead = null,
    string? Search = null,
    int Page = 1,
    int PageSize = 50);

public sealed record AdminBroadcastNotificationRequest(
    string Title,
    string Summary,
    string? Category = null,
    string? To = null,
    IReadOnlyList<Guid>? UserIds = null);

public sealed record AdminBroadcastNotificationResponse(int RecipientCount);

public sealed record AdminNotificationItemDto(
    Guid Id,
    Guid UserId,
    string RecipientName,
    string RecipientEmail,
    string Category,
    string Title,
    string Summary,
    string? To,
    bool IsRead,
    DateTimeOffset? ReadAt,
    DateTimeOffset CreatedAt);

public sealed record AdminNotificationFilterQuery(
    string? Search = null,
    string? Category = null,
    bool? IsRead = null,
    int Page = 1,
    int PageSize = 20);
