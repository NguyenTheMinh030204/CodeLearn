namespace CodeLearn.Api.Modules.Bookmarks.DTOs;

public sealed record ToggleBookmarkRequest(string TargetType, Guid TargetId);

public sealed record ToggleBookmarkResponse(bool IsBookmarked);

public sealed record BookmarkItemDto(
    Guid Id,
    string TargetType,
    Guid TargetId,
    string Title,
    string? Subtitle,
    string? Code,
    string Url,
    string? Badge,
    DateTimeOffset CreatedAt,
    bool IsLocked = false,
    string? LockReason = null);
