using System.Text.Json;
using CodeLearn.AI.Data;
using CodeLearn.AI.DTOs;
using CodeLearn.AI.Entities;
using CodeLearn.AI.Options;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CodeLearn.AI.Services;

public sealed class AiChatService(
    IAiDbContext db,
    ILlmClient llmClient,
    IQueryEmbeddingClient queryEmbeddingClient,
    IRedisCacheService cache,
    IOptions<AiOptions> options) : IAiChatService
{
    private readonly AiOptions _options = options.Value;

    public async Task<IReadOnlyList<AiConversationDto>> GetConversationsAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        return await db.AiConversations
            .AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.UpdatedAt)
            .Take(50)
            .Select(c => ToConversationDto(c))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<AiMessageDto>> GetMessagesAsync(
        Guid conversationId,
        Guid userId,
        CancellationToken ct = default)
    {
        var owned = await db.AiConversations
            .AsNoTracking()
            .AnyAsync(c => c.Id == conversationId && c.UserId == userId, ct);

        if (!owned)
        {
            throw new NotFoundException("Không tìm thấy cuộc hội thoại.", "AI_CONVERSATION_NOT_FOUND");
        }

        return await db.AiMessages
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId)
            .OrderBy(m => m.CreatedAt)
            .Select(m => ToMessageDto(m))
            .ToListAsync(ct);
    }

    public async Task<AiQuotaDto> GetQuotaAsync(Guid userId, CancellationToken ct = default)
    {
        var windowStart = DateTimeOffset.UtcNow.AddHours(-1);
        var used = await db.AiUsageLogs
            .AsNoTracking()
            .CountAsync(l => l.UserId == userId && l.CreatedAt >= windowStart, ct);

        var limit = Math.Max(1, _options.RateLimitPerHour);
        return new AiQuotaDto(used, limit, Math.Max(0, limit - used));
    }

    public async Task<SendAiMessageResponse> SendMessageAsync(
        Guid userId,
        SendAiMessageRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Content))
        {
            throw new AppException("Vui lòng nhập nội dung câu hỏi.", 400, "AI_EMPTY_CONTENT");
        }

        var mode = string.IsNullOrWhiteSpace(request.Mode) ? "Tutor" : request.Mode.Trim();
        if (!AiPromptBuilder.ValidModes.Contains(mode))
        {
            throw new AppException("Chế độ AI không hợp lệ.", 400, "AI_INVALID_MODE");
        }

        var quota = await GetQuotaAsync(userId, ct);
        if (quota.RemainingLastHour <= 0)
        {
            throw new AppException(
                "Bạn đã đạt giới hạn lượt hỏi AI trong giờ. Vui lòng thử lại sau.",
                429,
                "AI_RATE_LIMIT_EXCEEDED");
        }

        AiConversation? conversation = null;
        if (request.ConversationId is Guid convId)
        {
            conversation = await db.AiConversations
                .FirstOrDefaultAsync(c => c.Id == convId && c.UserId == userId, ct);

            if (conversation is null)
            {
                throw new NotFoundException("Không tìm thấy cuộc hội thoại.", "AI_CONVERSATION_NOT_FOUND");
            }
        }

        var effectiveCourseId = request.CourseId ?? conversation?.CourseId;
        var effectiveLessonId = request.LessonId ?? conversation?.LessonId;
        var effectiveProblemId = request.ProblemId ?? conversation?.ProblemId;
        var effectiveLanguageId = request.LanguageId ?? conversation?.LanguageId;

        var problemCtx = effectiveProblemId is Guid pid
            ? await ValidateAndGetProblemContextAsync(pid, ct)
            : null;

        var courseCtx = effectiveCourseId is Guid cid
            ? await ValidateAndGetCourseContextAsync(cid, userId, ct)
            : null;

        var lessonCtx = effectiveLessonId is Guid lid
            ? await ValidateAndGetLessonContextAsync(lid, userId, ct)
            : null;

        AiSubmissionContext? submissionCtx = null;
        if (request.SubmissionId is Guid sid)
        {
            submissionCtx = await db.GetAiSubmissionContextAsync(sid, userId, ct)
                ?? throw new NotFoundException("Không tìm thấy bài nộp tham chiếu.", "SUBMISSION_NOT_FOUND");

            // Ngăn người dùng gắn submission của bài tập kỳ thi để lách kiểm tra ProblemId.
            if (effectiveProblemId is null)
            {
                await ValidateAndGetProblemContextAsync(submissionCtx.ProblemId, ct);
            }
        }
        else if (problemCtx is not null && mode is "DebugAssistant" or "Hint" or "CodeReview")
        {
            submissionCtx = await db.GetLatestSubmissionForProblemAsync(problemCtx.Id, userId, ct);
        }

        var languageName = effectiveLanguageId is Guid langId
            ? await db.GetAiLanguageNameAsync(langId, ct)
            : null;

        IReadOnlyList<AiRagChunk> ragChunks = [];
        if ((mode is "LessonQA" or "Tutor") && (effectiveCourseId.HasValue || effectiveLessonId.HasValue))
        {
            var queryVector = await queryEmbeddingClient.TryGenerateQueryEmbeddingAsync(request.Content, ct);
            if (queryVector is not null)
            {
                var ragCourseId = lessonCtx?.CourseId ?? effectiveCourseId;
                ragChunks = await db.SearchLessonEmbeddingsAsync(
                    queryVector,
                    ragCourseId,
                    effectiveLessonId,
                    Math.Clamp(_options.RagTopK, 1, 10),
                    ct);
            }
        }

        AiLearnerProfile? learnerProfile = null;
        IReadOnlyList<AiRoadmapItem> roadmaps = [];
        IReadOnlyList<AiCatalogCourseItem> catalogCourses = [];
        IReadOnlyList<AiPracticeProblemSuggestion> practiceSuggestions = [];
        if (mode == "Tutor")
        {
            learnerProfile = await db.GetAiLearnerProfileAsync(userId, ct);
            if (courseCtx is null && lessonCtx is null && problemCtx is null)
            {
                catalogCourses = await GetOrSetCatalogCacheAsync(
                    "ai:catalog:courses",
                    () => db.GetPublishedCoursesForAiAsync(ct));
                roadmaps = await GetOrSetCatalogCacheAsync(
                    "ai:catalog:roadmaps",
                    () => db.GetPublishedRoadmapsForAiAsync(ct));
                practiceSuggestions = await db.GetSuggestedPracticeProblemsAsync(userId, 5, ct);
            }
        }

        IReadOnlyList<LlmChatTurn> history = [];
        if (conversation is not null)
        {
            var limit = Math.Max(2, _options.HistoryMessageLimit);
            var recent = await db.AiMessages
                .AsNoTracking()
                .Where(m => m.ConversationId == conversation.Id)
                .OrderByDescending(m => m.CreatedAt)
                .Take(limit)
                .Select(m => new { m.Role, m.Content, m.CreatedAt })
                .ToListAsync(ct);

            history = recent
                .OrderBy(m => m.CreatedAt)
                .Select(m => new LlmChatTurn(m.Role, m.Content))
                .ToList();
        }

        var systemInstruction = AiPromptBuilder.BuildSystemInstruction(mode);
        var userPrompt = AiPromptBuilder.BuildUserPrompt(
            request.Content,
            request.CodeSnapshot,
            languageName,
            courseCtx,
            lessonCtx,
            problemCtx,
            submissionCtx,
            ragChunks,
            catalogCourses,
            learnerProfile,
            roadmaps,
            practiceSuggestions);

        var llmResult = await llmClient.GenerateReplyAsync(
            new LlmCompletionRequest(systemInstruction, history, userPrompt, _options.MaxOutputTokens),
            ct);

        var now = DateTimeOffset.UtcNow;
        var trimmedContent = request.Content.Trim();

        if (conversation is null)
        {
            var title = trimmedContent.Length > 80 ? $"{trimmedContent[..80]}..." : trimmedContent;
            conversation = new AiConversation
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Mode = mode,
                Title = title,
                CourseId = effectiveCourseId,
                LessonId = effectiveLessonId,
                ProblemId = effectiveProblemId,
                LanguageId = effectiveLanguageId,
                CreatedAt = now,
                UpdatedAt = now
            };
            db.AiConversations.Add(conversation);
        }
        else
        {
            conversation.UpdatedAt = now;
        }

        var userMessage = new AiMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = conversation.Id,
            Conversation = conversation,
            Role = "User",
            Mode = mode,
            Content = trimmedContent,
            CodeSnapshot = string.IsNullOrWhiteSpace(request.CodeSnapshot) ? null : request.CodeSnapshot,
            SubmissionId = request.SubmissionId,
            CreatedAt = now
        };

        var assistantMessage = new AiMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = conversation.Id,
            Conversation = conversation,
            Role = "Assistant",
            Mode = mode,
            Content = llmResult.Content,
            CreatedAt = now.AddMilliseconds(1)
        };

        var usageLog = new AiUsageLog
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Mode = mode,
            TotalTokens = llmResult.TotalTokens,
            CreatedAt = now
        };

        db.AiMessages.Add(userMessage);
        db.AiMessages.Add(assistantMessage);
        db.AiUsageLogs.Add(usageLog);
        await db.SaveChangesAsync(ct);

        return new SendAiMessageResponse(
            ToConversationDto(conversation),
            ToMessageDto(userMessage),
            ToMessageDto(assistantMessage),
            Math.Max(0, quota.RemainingLastHour - 1));
    }

    public async Task DeleteConversationAsync(
        Guid conversationId,
        Guid userId,
        CancellationToken ct = default)
    {
        var conversation = await db.AiConversations
            .FirstOrDefaultAsync(c => c.Id == conversationId && c.UserId == userId, ct);

        if (conversation is null)
        {
            throw new NotFoundException("Không tìm thấy cuộc hội thoại.", "AI_CONVERSATION_NOT_FOUND");
        }

        db.AiConversations.Remove(conversation);
        await db.SaveChangesAsync(ct);
    }

    private async Task<AiProblemContext> ValidateAndGetProblemContextAsync(Guid problemId, CancellationToken ct)
    {
        var problem = await db.GetAiProblemContextAsync(problemId, ct)
            ?? throw new NotFoundException("Không tìm thấy bài tập.", "PROBLEM_NOT_FOUND");

        // Chặn hoàn toàn AI đối với bài tập thuộc phạm vi kỳ thi để phục vụ kiểm soát thi cử.
        if (problem.Scope.Equals("Contest", StringComparison.OrdinalIgnoreCase) || problem.IsInActiveContest)
        {
            throw new ForbiddenException(
                "Trợ lý AI đã bị tắt cho bài tập thuộc kỳ thi.",
                "AI_DISABLED_FOR_CONTEST");
        }

        return problem;
    }

    private async Task<AiCourseContext> ValidateAndGetCourseContextAsync(
        Guid courseId,
        Guid userId,
        CancellationToken ct)
    {
        return await db.GetAiCourseContextAsync(courseId, userId, ct)
            ?? throw new ForbiddenException(
                "Bạn không có quyền truy cập ngữ cảnh khóa học này.",
                "AI_COURSE_ACCESS_DENIED");
    }

    private async Task<AiLessonContext> ValidateAndGetLessonContextAsync(
        Guid lessonId,
        Guid userId,
        CancellationToken ct)
    {
        return await db.GetAiLessonContextAsync(lessonId, userId, ct)
            ?? throw new ForbiddenException(
                "Bạn không có quyền truy cập ngữ cảnh bài học này.",
                "AI_LESSON_ACCESS_DENIED");
    }

    private async Task<IReadOnlyList<T>> GetOrSetCatalogCacheAsync<T>(
        string key,
        Func<Task<IReadOnlyList<T>>> factory)
    {
        try
        {
            var cached = await cache.GetAsync(key);
            if (!string.IsNullOrEmpty(cached))
            {
                var parsed = JsonSerializer.Deserialize<List<T>>(cached);
                if (parsed is not null)
                {
                    return parsed;
                }
            }
        }
        catch
        {
            // Bỏ qua lỗi Redis tạm thời để fallback trực tiếp sang DB.
        }

        var fresh = await factory();
        try
        {
            await cache.SetAsync(key, JsonSerializer.Serialize(fresh), TimeSpan.FromMinutes(5));
        }
        catch
        {
            // Bỏ qua lỗi ghi cache.
        }

        return fresh;
    }

    private static AiConversationDto ToConversationDto(AiConversation c) => new(
        c.Id,
        c.Mode,
        c.Title,
        c.CourseId,
        c.LessonId,
        c.ProblemId,
        c.LanguageId,
        c.CreatedAt,
        c.UpdatedAt);

    private static AiMessageDto ToMessageDto(AiMessage m) => new(
        m.Id,
        m.ConversationId,
        m.Role,
        m.Mode,
        m.Content,
        m.CodeSnapshot,
        m.SubmissionId,
        m.CreatedAt);
}
