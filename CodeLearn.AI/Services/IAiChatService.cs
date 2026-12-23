using CodeLearn.AI.DTOs;

namespace CodeLearn.AI.Services;

public interface IAiChatService
{
    Task<IReadOnlyList<AiConversationDto>> GetConversationsAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<AiMessageDto>> GetMessagesAsync(Guid conversationId, Guid userId, CancellationToken ct = default);
    Task<AiQuotaDto> GetQuotaAsync(Guid userId, CancellationToken ct = default);
    Task<SendAiMessageResponse> SendMessageAsync(Guid userId, SendAiMessageRequest request, CancellationToken ct = default);
    Task DeleteConversationAsync(Guid conversationId, Guid userId, CancellationToken ct = default);
}
