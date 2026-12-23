using CodeLearn.CommunityChat.DTOs;

namespace CodeLearn.CommunityChat.Services;

public interface ICommunityChatService
{
    Task<CommunityChatStatusDto> GetStatusAsync(Guid userId, CancellationToken ct = default);
    Task<CommunityChatStatusDto> JoinAsync(Guid userId, CancellationToken ct = default);
    Task MarkAsReadAsync(Guid userId, CancellationToken ct = default);

    Task<IReadOnlyList<CommunityChatMessageDto>> GetMessagesAsync(
        Guid userId,
        bool isAdmin,
        Guid? beforeId,
        int limit = 40,
        CancellationToken ct = default);

    Task<UploadChatImageResponse> UploadImageAsync(
        Guid userId,
        bool isAdmin,
        Stream stream,
        string contentType,
        long size,
        CancellationToken ct = default);

    Task<CommunityChatMessageDto> SendMessageAsync(
        Guid userId,
        bool isAdmin,
        SendCommunityMessageRequest request,
        CancellationToken ct = default);

    Task<CommunityChatMessageDto> RecallMessageAsync(
        Guid userId,
        Guid messageId,
        CancellationToken ct = default);

    Task<CommunityChatMessageDto> ToggleReactionAsync(
        Guid userId,
        bool isAdmin,
        Guid messageId,
        ToggleReactionRequest request,
        CancellationToken ct = default);

    Task<PagedAdminChatMessagesResponse> AdminGetMessagesAsync(
        string? search,
        bool includeModerated,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default);

    Task<CommunityChatMessageDto> AdminRemoveMessageAsync(
        Guid adminUserId,
        Guid messageId,
        AdminRemoveMessageRequest request,
        CancellationToken ct = default);

    Task<CommunityChatStatusDto> AdminSetMuteAsync(
        Guid targetUserId,
        AdminMuteMemberRequest request,
        CancellationToken ct = default);

    Task<IReadOnlyList<CommunityChatMemberDto>> GetMembersAsync(
        Guid userId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<IReadOnlyList<CommunityChatMemberDto>> AdminGetMembersAsync(
        string? search,
        CancellationToken ct = default);

    Task<CommunityChatMemberDto> AdminUpdateMemberAppearanceAsync(
        Guid targetUserId,
        AdminUpdateMemberAppearanceRequest request,
        CancellationToken ct = default);
}
