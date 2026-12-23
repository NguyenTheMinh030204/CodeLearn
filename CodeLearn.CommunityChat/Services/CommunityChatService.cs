using System.Text.RegularExpressions;
using CodeLearn.CommunityChat.Data;
using CodeLearn.CommunityChat.DTOs;
using CodeLearn.CommunityChat.Entities;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Storage;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.CommunityChat.Services;

public sealed class CommunityChatService(
    ICommunityChatDbContext db,
    IStorageService storage,
    ICommunityChatRealtimeNotifier notifier) : ICommunityChatService
{
    private const int MaxContentLength = 1000;
    private const int MaxBadgeLength = 40;
    private const long MaxImageBytes = 5 * 1024 * 1024;
    private const string ChatStoragePrefix = "community-chat/";
    private static readonly Regex HexColorRegex = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    private static readonly Dictionary<string, string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp",
        ["image/gif"] = ".gif",
    };

    public async Task<CommunityChatStatusDto> GetStatusAsync(Guid userId, CancellationToken ct = default)
    {
        var member = await db.CommunityChatMembers
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.UserId == userId, ct);

        if (member is null)
        {
            return new CommunityChatStatusDto(false, null, null, false, null, 0);
        }

        var since = member.LastReadAt ?? member.JoinedAt;
        var unreadCount = await db.CommunityChatMessages
            .AsNoTracking()
            .CountAsync(m =>
                m.UserId != userId &&
                m.RecalledAt == null &&
                m.RemovedAt == null &&
                m.CreatedAt > since,
                ct);

        var isMuted = member.MutedUntil.HasValue && member.MutedUntil.Value > DateTimeOffset.UtcNow;
        return new CommunityChatStatusDto(true, member.JoinedAt, member.LastReadAt, isMuted, isMuted ? member.MutedUntil : null, unreadCount);
    }

    public async Task<CommunityChatStatusDto> JoinAsync(Guid userId, CancellationToken ct = default)
    {
        var existing = await db.CommunityChatMembers
            .FirstOrDefaultAsync(m => m.UserId == userId, ct);

        if (existing is null)
        {
            var now = DateTimeOffset.UtcNow;
            existing = new CommunityChatMember
            {
                UserId = userId,
                JoinedAt = now,
                LastReadAt = now
            };
            db.CommunityChatMembers.Add(existing);
            await db.SaveChangesAsync(ct);

            var users = await db.GetChatUserSummariesAsync([userId], ct);
            users.TryGetValue(userId, out var u);
            await notifier.NotifyMemberJoinedAsync(new CommunityChatMemberDto(
                existing.UserId,
                u?.FullName ?? "Người dùng",
                u?.AvatarUrl,
                u?.Role ?? "Learner",
                existing.ChatBadge,
                existing.NameColor,
                existing.JoinedAt,
                false,
                null), ct);
        }

        var isMuted = existing.MutedUntil.HasValue && existing.MutedUntil.Value > DateTimeOffset.UtcNow;
        return new CommunityChatStatusDto(true, existing.JoinedAt, existing.LastReadAt, isMuted, isMuted ? existing.MutedUntil : null, 0);
    }

    public async Task MarkAsReadAsync(Guid userId, CancellationToken ct = default)
    {
        var member = await db.CommunityChatMembers
            .FirstOrDefaultAsync(m => m.UserId == userId, ct);
        if (member is null) return;

        member.LastReadAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<CommunityChatMessageDto>> GetMessagesAsync(
        Guid userId,
        bool isAdmin,
        Guid? beforeId,
        int limit = 40,
        CancellationToken ct = default)
    {
        if (!isAdmin)
        {
            var hasJoined = await db.CommunityChatMembers
                .AsNoTracking()
                .AnyAsync(m => m.UserId == userId, ct);
            if (!hasJoined)
            {
                throw new ForbiddenException("Bạn cần tham gia chat cộng đồng trước khi xem tin nhắn.", "CHAT_NOT_JOINED");
            }
        }

        var safeLimit = Math.Clamp(limit, 1, 100);
        var query = db.CommunityChatMessages
            .AsNoTracking()
            .Include(m => m.Reactions)
            .Include(m => m.ReplyToMessage)
            .AsQueryable();

        if (beforeId.HasValue)
        {
            var anchor = await db.CommunityChatMessages
                .AsNoTracking()
                .Where(m => m.Id == beforeId.Value)
                .Select(m => new { m.CreatedAt, m.Id })
                .FirstOrDefaultAsync(ct);

            if (anchor is not null)
            {
                query = query.Where(m =>
                    m.CreatedAt < anchor.CreatedAt ||
                    (m.CreatedAt == anchor.CreatedAt && m.Id.CompareTo(anchor.Id) < 0));
            }
        }

        var rows = await query
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(safeLimit)
            .ToListAsync(ct);

        rows.Reverse();
        if (!beforeId.HasValue)
        {
            var member = await db.CommunityChatMembers
                .FirstOrDefaultAsync(m => m.UserId == userId, ct);
            if (member is not null)
            {
                member.LastReadAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);
            }
        }
        return await MapMessagesAsync(rows, userId, ct);
    }

    public async Task<UploadChatImageResponse> UploadImageAsync(
        Guid userId,
        bool isAdmin,
        Stream stream,
        string contentType,
        long size,
        CancellationToken ct = default)
    {
        await EnsureActiveMemberCanPostAsync(userId, isAdmin, ct);

        if (size <= 0 || size > MaxImageBytes)
        {
            throw new AppException("Ảnh đính kèm phải có dung lượng từ 1 byte đến 5 MB.", 400, "INVALID_IMAGE_SIZE");
        }

        if (!AllowedImageExtensions.TryGetValue(contentType, out var ext))
        {
            throw new AppException("Chỉ hỗ trợ định dạng ảnh JPG, PNG, WEBP hoặc GIF.", 400, "INVALID_IMAGE_TYPE");
        }

        await using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        if (!HasValidImageSignature(bytes, ext))
        {
            throw new AppException("Nội dung tệp ảnh không hợp lệ.", 400, "INVALID_IMAGE_CONTENT");
        }

        buffer.Position = 0;
        var objectName = $"{ChatStoragePrefix}{userId:N}/{Guid.NewGuid():N}{ext}";
        var url = await storage.UploadFileAsync(buffer, objectName, contentType, bytes.Length, ct);
        return new UploadChatImageResponse(url);
    }

    public async Task<CommunityChatMessageDto> SendMessageAsync(
        Guid userId,
        bool isAdmin,
        SendCommunityMessageRequest request,
        CancellationToken ct = default)
    {
        await EnsureActiveMemberCanPostAsync(userId, isAdmin, ct);

        var content = request.Content?.Trim() ?? string.Empty;
        var imageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim();

        if (string.IsNullOrEmpty(content) && imageUrl is null)
        {
            throw new AppException("Vui lòng nhập nội dung hoặc đính kèm ảnh.", 400, "EMPTY_MESSAGE");
        }

        if (content.Length > MaxContentLength)
        {
            throw new AppException($"Tin nhắn không được vượt quá {MaxContentLength} ký tự.", 400, "MESSAGE_TOO_LONG");
        }

        if (imageUrl is not null && !imageUrl.Contains(ChatStoragePrefix, StringComparison.Ordinal))
        {
            throw new AppException("Đường dẫn ảnh không hợp lệ.", 400, "INVALID_IMAGE_URL");
        }

        if (request.ReplyToMessageId.HasValue)
        {
            var replyExists = await db.CommunityChatMessages
                .AsNoTracking()
                .AnyAsync(m => m.Id == request.ReplyToMessageId.Value, ct);
            if (!replyExists)
            {
                throw new NotFoundException("Không tìm thấy tin nhắn được trả lời.", "REPLY_TARGET_NOT_FOUND");
            }
        }

        var message = new CommunityChatMessage
        {
            UserId = userId,
            Content = content,
            ImageUrl = imageUrl,
            ReplyToMessageId = request.ReplyToMessageId,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.CommunityChatMessages.Add(message);
        await db.SaveChangesAsync(ct);

        var hydrated = await LoadSingleHydratedMessageAsync(message.Id, userId, ct);
        await notifier.BroadcastMessageCreatedAsync(hydrated, ct);
        return hydrated;
    }

    public async Task<CommunityChatMessageDto> RecallMessageAsync(
        Guid userId,
        Guid messageId,
        CancellationToken ct = default)
    {
        var message = await db.CommunityChatMessages
            .FirstOrDefaultAsync(m => m.Id == messageId, ct)
            ?? throw new NotFoundException("Không tìm thấy tin nhắn.", "MESSAGE_NOT_FOUND");

        if (message.UserId != userId)
        {
            throw new ForbiddenException("Bạn chỉ có thể thu hồi tin nhắn của chính mình.", "FORBIDDEN");
        }

        if (message.RemovedAt.HasValue)
        {
            throw new AppException("Tin nhắn này đã bị quản trị viên gỡ.", 400, "ALREADY_REMOVED");
        }

        if (!message.RecalledAt.HasValue)
        {
            var oldImage = message.ImageUrl;
            message.RecalledAt = DateTimeOffset.UtcNow;
            message.Content = string.Empty;
            message.ImageUrl = null;
            await db.SaveChangesAsync(ct);

            if (!string.IsNullOrWhiteSpace(oldImage))
            {
                await storage.DeleteFileByUrlAsync(oldImage, ChatStoragePrefix, ct);
            }
        }

        var hydrated = await LoadSingleHydratedMessageAsync(message.Id, userId, ct);
        await notifier.BroadcastMessageUpdatedAsync(hydrated, ct);
        return hydrated;
    }

    public async Task<CommunityChatMessageDto> ToggleReactionAsync(
        Guid userId,
        bool isAdmin,
        Guid messageId,
        ToggleReactionRequest request,
        CancellationToken ct = default)
    {
        await EnsureActiveMemberCanPostAsync(userId, isAdmin, ct);

        var emoji = request.Emoji?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(emoji) || emoji.Length > 16)
        {
            throw new AppException("Biểu tượng cảm xúc không hợp lệ.", 400, "INVALID_EMOJI");
        }

        var message = await db.CommunityChatMessages
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == messageId, ct)
            ?? throw new NotFoundException("Không tìm thấy tin nhắn.", "MESSAGE_NOT_FOUND");

        if (message.RecalledAt.HasValue || message.RemovedAt.HasValue)
        {
            throw new AppException("Không thể thả cảm xúc vào tin nhắn đã thu hồi hoặc bị gỡ.", 400, "MESSAGE_UNAVAILABLE");
        }

        var existing = await db.CommunityChatReactions
            .FirstOrDefaultAsync(r => r.MessageId == messageId && r.UserId == userId, ct);

        if (existing is null)
        {
            db.CommunityChatReactions.Add(new CommunityChatReaction
            {
                MessageId = messageId,
                UserId = userId,
                Emoji = emoji,
                CreatedAt = DateTimeOffset.UtcNow
            });
        }
        else if (existing.Emoji == emoji)
        {
            db.CommunityChatReactions.Remove(existing);
        }
        else
        {
            existing.Emoji = emoji;
        }

        await db.SaveChangesAsync(ct);

        var hydrated = await LoadSingleHydratedMessageAsync(messageId, userId, ct);
        await notifier.BroadcastMessageUpdatedAsync(hydrated, ct);
        return hydrated;
    }

    public async Task<PagedAdminChatMessagesResponse> AdminGetMessagesAsync(
        string? search,
        bool includeModerated,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.CommunityChatMessages.AsNoTracking().AsQueryable();
        if (!includeModerated)
        {
            query = query.Where(m => m.RecalledAt == null && m.RemovedAt == null);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(m => m.Content.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(ct);
        if (totalCount == 0)
        {
            return new PagedAdminChatMessagesResponse([], 0, safePage, safePageSize);
        }

        var rows = await query
            .OrderByDescending(m => m.CreatedAt)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(ct);

        var userIds = rows.Select(r => r.UserId).Distinct().ToList();
        var users = await db.GetChatUserSummariesAsync(userIds, ct);
        var members = await db.CommunityChatMembers
            .AsNoTracking()
            .Where(m => userIds.Contains(m.UserId))
            .ToDictionaryAsync(m => m.UserId, ct);

        var now = DateTimeOffset.UtcNow;
        var items = rows.Select(m =>
        {
            users.TryGetValue(m.UserId, out var u);
            members.TryGetValue(m.UserId, out var member);
            var isMuted = member?.MutedUntil.HasValue == true && member.MutedUntil.Value > now;
            return new AdminCommunityChatMessageDto(
                m.Id,
                m.UserId,
                u?.FullName ?? "Người dùng",
                u?.AvatarUrl,
                u?.Role ?? "Learner",
                m.Content,
                m.ImageUrl,
                m.CreatedAt,
                m.RecalledAt.HasValue,
                m.RemovedAt.HasValue,
                m.RemovalReason,
                isMuted,
                isMuted ? member!.MutedUntil : null);
        }).ToList();

        return new PagedAdminChatMessagesResponse(items, totalCount, safePage, safePageSize);
    }

    public async Task<CommunityChatMessageDto> AdminRemoveMessageAsync(
        Guid adminUserId,
        Guid messageId,
        AdminRemoveMessageRequest request,
        CancellationToken ct = default)
    {
        var message = await db.CommunityChatMessages
            .FirstOrDefaultAsync(m => m.Id == messageId, ct)
            ?? throw new NotFoundException("Không tìm thấy tin nhắn.", "MESSAGE_NOT_FOUND");

        var reason = string.IsNullOrWhiteSpace(request.Reason)
            ? "Vi phạm quy tắc cộng đồng"
            : request.Reason.Trim();
        if (reason.Length > 300)
        {
            reason = reason[..300];
        }

        var oldImage = message.ImageUrl;
        message.RemovedAt = DateTimeOffset.UtcNow;
        message.RemovedByUserId = adminUserId;
        message.RemovalReason = reason;
        message.Content = string.Empty;
        message.ImageUrl = null;
        await db.SaveChangesAsync(ct);

        if (!string.IsNullOrWhiteSpace(oldImage))
        {
            await storage.DeleteFileByUrlAsync(oldImage, ChatStoragePrefix, ct);
        }

        var hydrated = await LoadSingleHydratedMessageAsync(message.Id, adminUserId, ct);
        await notifier.BroadcastMessageUpdatedAsync(hydrated, ct);
        return hydrated;
    }

    public async Task<CommunityChatStatusDto> AdminSetMuteAsync(
        Guid targetUserId,
        AdminMuteMemberRequest request,
        CancellationToken ct = default)
    {
        var member = await db.CommunityChatMembers
            .FirstOrDefaultAsync(m => m.UserId == targetUserId, ct)
            ?? throw new NotFoundException("Người dùng chưa tham gia phòng chat.", "MEMBER_NOT_FOUND");

        member.MutedUntil = request.MuteMinutes > 0
            ? DateTimeOffset.UtcNow.AddMinutes(request.MuteMinutes)
            : null;

        await db.SaveChangesAsync(ct);
        await notifier.NotifyMemberMuteChangedAsync(targetUserId, member.MutedUntil, ct);

        var isMuted = member.MutedUntil.HasValue && member.MutedUntil.Value > DateTimeOffset.UtcNow;
        return new CommunityChatStatusDto(true, member.JoinedAt, member.LastReadAt, isMuted, isMuted ? member.MutedUntil : null, 0);
    }

    public async Task<IReadOnlyList<CommunityChatMemberDto>> GetMembersAsync(
        Guid userId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        if (!isAdmin)
        {
            var hasJoined = await db.CommunityChatMembers
                .AsNoTracking()
                .AnyAsync(m => m.UserId == userId, ct);
            if (!hasJoined)
            {
                throw new ForbiddenException("Bạn cần tham gia chat cộng đồng trước khi xem thành viên.", "CHAT_NOT_JOINED");
            }
        }

        return await AdminGetMembersAsync(null, ct);
    }

    public async Task<IReadOnlyList<CommunityChatMemberDto>> AdminGetMembersAsync(
        string? search,
        CancellationToken ct = default)
    {
        var members = await db.CommunityChatMembers
            .AsNoTracking()
            .OrderByDescending(m => m.JoinedAt)
            .ToListAsync(ct);

        if (members.Count == 0)
        {
            return [];
        }

        var userIds = members.Select(m => m.UserId).Distinct().ToList();
        var users = await db.GetChatUserSummariesAsync(userIds, ct);
        var now = DateTimeOffset.UtcNow;
        var term = search?.Trim().ToLower();

        var result = new List<CommunityChatMemberDto>(members.Count);
        foreach (var member in members)
        {
            users.TryGetValue(member.UserId, out var u);
            var fullName = u?.FullName ?? "Người dùng";
            if (!string.IsNullOrEmpty(term) &&
                !fullName.ToLower().Contains(term) &&
                !(member.ChatBadge?.ToLower().Contains(term) ?? false))
            {
                continue;
            }

            var isMuted = member.MutedUntil.HasValue && member.MutedUntil.Value > now;
            result.Add(new CommunityChatMemberDto(
                member.UserId,
                fullName,
                u?.AvatarUrl,
                u?.Role ?? "Learner",
                member.ChatBadge,
                member.NameColor,
                member.JoinedAt,
                isMuted,
                isMuted ? member.MutedUntil : null));
        }

        return result;
    }

    public async Task<CommunityChatMemberDto> AdminUpdateMemberAppearanceAsync(
        Guid targetUserId,
        AdminUpdateMemberAppearanceRequest request,
        CancellationToken ct = default)
    {
        var member = await db.CommunityChatMembers
            .FirstOrDefaultAsync(m => m.UserId == targetUserId, ct)
            ?? throw new NotFoundException("Người dùng chưa tham gia phòng chat.", "MEMBER_NOT_FOUND");

        var badge = string.IsNullOrWhiteSpace(request.ChatBadge) ? null : request.ChatBadge.Trim();
        if (badge is not null && badge.Length > MaxBadgeLength)
        {
            throw new AppException($"Huy hiệu không được vượt quá {MaxBadgeLength} ký tự.", 400, "BADGE_TOO_LONG");
        }

        var color = string.IsNullOrWhiteSpace(request.NameColor) ? null : request.NameColor.Trim();
        if (color is not null && !HexColorRegex.IsMatch(color))
        {
            throw new AppException("Mã màu tên không hợp lệ (định dạng #RRGGBB).", 400, "INVALID_NAME_COLOR");
        }

        member.ChatBadge = badge;
        member.NameColor = color;
        await db.SaveChangesAsync(ct);

        await notifier.NotifyMemberAppearanceUpdatedAsync(targetUserId, badge, color, ct);

        var users = await db.GetChatUserSummariesAsync([targetUserId], ct);
        users.TryGetValue(targetUserId, out var u);
        var isMuted = member.MutedUntil.HasValue && member.MutedUntil.Value > DateTimeOffset.UtcNow;

        return new CommunityChatMemberDto(
            member.UserId,
            u?.FullName ?? "Người dùng",
            u?.AvatarUrl,
            u?.Role ?? "Learner",
            member.ChatBadge,
            member.NameColor,
            member.JoinedAt,
            isMuted,
            isMuted ? member.MutedUntil : null);
    }

    private async Task EnsureActiveMemberCanPostAsync(Guid userId, bool isAdmin, CancellationToken ct)
    {
        var member = await db.CommunityChatMembers
            .FirstOrDefaultAsync(m => m.UserId == userId, ct);

        if (member is null)
        {
            if (isAdmin)
            {
                member = new CommunityChatMember
                {
                    UserId = userId,
                    JoinedAt = DateTimeOffset.UtcNow
                };
                db.CommunityChatMembers.Add(member);
                await db.SaveChangesAsync(ct);
                return;
            }

            throw new ForbiddenException("Bạn cần bấm Tham gia chat trước khi gửi tin nhắn.", "CHAT_NOT_JOINED");
        }

        if (member.MutedUntil.HasValue && member.MutedUntil.Value > DateTimeOffset.UtcNow)
        {
            throw new ForbiddenException(
                $"Tài khoản của bạn đang bị tạm khóa chat đến {member.MutedUntil.Value:HH:mm dd/MM/yyyy}.",
                "CHAT_MUTED");
        }
    }

    private async Task<CommunityChatMessageDto> LoadSingleHydratedMessageAsync(
        Guid messageId,
        Guid viewerUserId,
        CancellationToken ct)
    {
        var msg = await db.CommunityChatMessages
            .AsNoTracking()
            .Include(m => m.Reactions)
            .Include(m => m.ReplyToMessage)
            .FirstAsync(m => m.Id == messageId, ct);

        var list = await MapMessagesAsync([msg], viewerUserId, ct);
        return list[0];
    }

    private async Task<IReadOnlyList<CommunityChatMessageDto>> MapMessagesAsync(
        IReadOnlyList<CommunityChatMessage> rows,
        Guid viewerUserId,
        CancellationToken ct)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var userIds = rows
            .Select(r => r.UserId)
            .Concat(rows.Where(r => r.ReplyToMessage is not null).Select(r => r.ReplyToMessage!.UserId))
            .Distinct()
            .ToList();

        var users = await db.GetChatUserSummariesAsync(userIds, ct);
        var memberAppearances = await db.CommunityChatMembers
            .AsNoTracking()
            .Where(m => userIds.Contains(m.UserId))
            .Select(m => new { m.UserId, m.ChatBadge, m.NameColor })
            .ToDictionaryAsync(m => m.UserId, ct);

        return rows.Select(m =>
        {
            users.TryGetValue(m.UserId, out var sender);
            memberAppearances.TryGetValue(m.UserId, out var appearance);

            CommunityChatReplyPreviewDto? replyPreview = null;
            if (m.ReplyToMessage is not null)
            {
                users.TryGetValue(m.ReplyToMessage.UserId, out var replySender);
                var replyRecalled = m.ReplyToMessage.RecalledAt.HasValue;
                var replyRemoved = m.ReplyToMessage.RemovedAt.HasValue;
                var previewText = replyRemoved
                    ? "Tin nhắn đã bị quản trị viên gỡ"
                    : replyRecalled
                        ? "Tin nhắn đã được thu hồi"
                        : !string.IsNullOrWhiteSpace(m.ReplyToMessage.Content)
                            ? (m.ReplyToMessage.Content.Length > 80
                                ? m.ReplyToMessage.Content[..80] + "..."
                                : m.ReplyToMessage.Content)
                            : "[Hình ảnh]";

                replyPreview = new CommunityChatReplyPreviewDto(
                    m.ReplyToMessage.Id,
                    m.ReplyToMessage.UserId,
                    replySender?.FullName ?? "Người dùng",
                    previewText,
                    !string.IsNullOrWhiteSpace(m.ReplyToMessage.ImageUrl),
                    replyRecalled,
                    replyRemoved);
            }

            var reactionGroups = m.Reactions
                .GroupBy(r => r.Emoji)
                .Select(g => new CommunityChatReactionGroupDto(
                    g.Key,
                    g.Count(),
                    g.Any(x => x.UserId == viewerUserId),
                    g.Select(x => x.UserId).ToList()))
                .OrderByDescending(g => g.Count)
                .ToList();

            var isRecalled = m.RecalledAt.HasValue;
            var isRemoved = m.RemovedAt.HasValue;

            return new CommunityChatMessageDto(
                m.Id,
                m.UserId,
                sender?.FullName ?? "Người dùng",
                sender?.AvatarUrl,
                sender?.Role ?? "Learner",
                appearance?.ChatBadge,
                appearance?.NameColor,
                isRemoved || isRecalled ? string.Empty : m.Content,
                isRemoved || isRecalled ? null : m.ImageUrl,
                replyPreview,
                isRemoved || isRecalled ? [] : reactionGroups,
                m.CreatedAt,
                isRecalled,
                isRemoved,
                isRemoved ? m.RemovalReason : null);
        }).ToList();
    }

    private static bool HasValidImageSignature(byte[] bytes, string ext)
    {
        if (bytes.Length < 12) return false;
        return ext switch
        {
            ".jpg" => bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
            ".png" => bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47,
            ".gif" => bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x38,
            ".webp" => bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46
                       && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50,
            _ => false,
        };
    }
}
