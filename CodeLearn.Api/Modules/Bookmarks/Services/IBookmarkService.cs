using CodeLearn.Api.Modules.Bookmarks.DTOs;

namespace CodeLearn.Api.Modules.Bookmarks.Services;

public interface IBookmarkService
{
    Task<IReadOnlyList<BookmarkItemDto>> GetMyBookmarksAsync(
        Guid userId,
        string? targetType,
        CancellationToken ct = default);

    Task<ToggleBookmarkResponse> CheckAsync(
        Guid userId,
        string targetType,
        Guid targetId,
        CancellationToken ct = default);

    Task<ToggleBookmarkResponse> ToggleAsync(
        Guid userId,
        ToggleBookmarkRequest request,
        CancellationToken ct = default);
}
