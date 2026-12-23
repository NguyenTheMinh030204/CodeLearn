namespace CodeLearn.AI.DTOs;

public sealed record AiConversationDto(
    Guid Id,
    string Mode,
    string Title,
    Guid? CourseId,
    Guid? LessonId,
    Guid? ProblemId,
    Guid? LanguageId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record AiMessageDto(
    Guid Id,
    Guid ConversationId,
    string Role,
    string? Mode,
    string Content,
    string? CodeSnapshot,
    Guid? SubmissionId,
    DateTimeOffset CreatedAt);

public sealed record SendAiMessageRequest(
    Guid? ConversationId,
    string Mode,
    string Content,
    string? CodeSnapshot,
    Guid? CourseId,
    Guid? LessonId,
    Guid? ProblemId,
    Guid? LanguageId,
    Guid? SubmissionId);

public sealed record SendAiMessageResponse(
    AiConversationDto Conversation,
    AiMessageDto UserMessage,
    AiMessageDto AssistantMessage,
    int RemainingHourlyQuota);

public sealed record AiQuotaDto(
    int UsedLastHour,
    int LimitPerHour,
    int RemainingLastHour);

public sealed record AdminAiLessonRagDto(
    Guid Id,
    Guid ChapterId,
    string Title,
    string CourseTitle,
    string EmbeddingStatus,
    int ChunkCount,
    DateTimeOffset? LastEmbeddedAt);

public sealed record AdminAiUsageLogDto(
    Guid Id,
    Guid UserId,
    string UserName,
    string Mode,
    int TotalTokens,
    string Status,
    DateTimeOffset CreatedAt);

public sealed record AdminAiModeDistributionDto(
    string Mode,
    int Count,
    int Tokens);

public sealed record AdminAiMonitoringDto(
    IReadOnlyList<AdminAiLessonRagDto> Lessons,
    int TotalConversations,
    IReadOnlyList<AdminAiUsageLogDto> UsageLogs,
    IReadOnlyList<AdminAiModeDistributionDto> ModeDistribution);
