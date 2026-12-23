namespace CodeLearn.CommunityChat.DTOs;

public sealed record CommunityChatStatusDto(
    bool HasJoined,
    DateTimeOffset? JoinedAt,
    DateTimeOffset? LastReadAt,
    bool IsMuted,
    DateTimeOffset? MutedUntil,
    int UnreadCount);

public sealed record CommunityChatReplyPreviewDto(
    Guid Id,
    Guid SenderId,
    string SenderName,
    string ContentPreview,
    bool HasImage,
    bool IsRecalled,
    bool IsRemovedByAdmin);

public sealed record CommunityChatReactionGroupDto(
    string Emoji,
    int Count,
    bool ReactedByMe,
    IReadOnlyList<Guid> UserIds);

public sealed record CommunityChatMessageDto(
    Guid Id,
    Guid SenderId,
    string SenderName,
    string? SenderAvatarUrl,
    string SenderRole,
    string? SenderBadge,
    string? SenderNameColor,
    string Content,
    string? ImageUrl,
    CommunityChatReplyPreviewDto? ReplyTo,
    IReadOnlyList<CommunityChatReactionGroupDto> Reactions,
    DateTimeOffset CreatedAt,
    bool IsRecalled,
    bool IsRemovedByAdmin,
    string? RemovalReason);

public sealed record SendCommunityMessageRequest(
    string? Content,
    string? ImageUrl,
    Guid? ReplyToMessageId);

public sealed record ToggleReactionRequest(string Emoji);

public sealed record UploadChatImageResponse(string ImageUrl);

public sealed record AdminRemoveMessageRequest(string? Reason);

public sealed record AdminMuteMemberRequest(int MuteMinutes);

public sealed record AdminUpdateMemberAppearanceRequest(
    string? ChatBadge,
    string? NameColor);

public sealed record CommunityChatMemberDto(
    Guid UserId,
    string FullName,
    string? AvatarUrl,
    string Role,
    string? ChatBadge,
    string? NameColor,
    DateTimeOffset JoinedAt,
    bool IsMuted,
    DateTimeOffset? MutedUntil);

public sealed record AdminCommunityChatMessageDto(
    Guid Id,
    Guid SenderId,
    string SenderName,
    string? SenderAvatarUrl,
    string SenderRole,
    string Content,
    string? ImageUrl,
    DateTimeOffset CreatedAt,
    bool IsRecalled,
    bool IsRemovedByAdmin,
    string? RemovalReason,
    bool IsSenderMuted,
    DateTimeOffset? SenderMutedUntil);

public sealed record PagedAdminChatMessagesResponse(
    IReadOnlyList<AdminCommunityChatMessageDto> Items,
    int TotalCount,
    int Page,
    int PageSize);
