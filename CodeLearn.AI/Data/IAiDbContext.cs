using CodeLearn.AI.DTOs;
using CodeLearn.AI.Entities;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.AI.Data;

public sealed record AiCourseContext(
    Guid Id,
    string Title,
    string Level,
    string? Description);

public sealed record AiLessonContext(
    Guid Id,
    Guid CourseId,
    string CourseTitle,
    string Title,
    string ContentMarkdown);

public sealed record AiProblemContext(
    Guid Id,
    string Code,
    string Title,
    string Difficulty,
    string Scope,
    bool IsInActiveContest,
    string DescriptionMarkdown,
    int TimeLimitMs,
    int MemoryLimitKb,
    IReadOnlyList<(string Input, string ExpectedOutput)> SampleTests);

public sealed record AiSubmissionContext(
    Guid Id,
    Guid ProblemId,
    string Status,
    string? CompileOutput,
    string? ErrorMessage,
    string SourceCode);

public sealed record AiRagChunk(
    Guid LessonId,
    string LessonTitle,
    int ChunkIndex,
    string ChunkContent);

public sealed record AiCatalogCourseItem(
    Guid Id,
    string Title,
    string Level,
    string CategoryName);

public interface IAiDbContext
{
    DbSet<AiConversation> AiConversations { get; }
    DbSet<AiMessage> AiMessages { get; }
    DbSet<AiUsageLog> AiUsageLogs { get; }
    DbSet<LessonEmbedding> LessonEmbeddings { get; }

    Task<AiCourseContext?> GetAiCourseContextAsync(Guid courseId, Guid userId, CancellationToken ct = default);
    Task<AiLessonContext?> GetAiLessonContextAsync(Guid lessonId, Guid userId, CancellationToken ct = default);
    Task<AiProblemContext?> GetAiProblemContextAsync(Guid problemId, CancellationToken ct = default);
    Task<AiSubmissionContext?> GetAiSubmissionContextAsync(Guid submissionId, Guid userId, CancellationToken ct = default);
    Task<string?> GetAiLanguageNameAsync(Guid languageId, CancellationToken ct = default);
    Task<IReadOnlyList<AiRagChunk>> SearchLessonEmbeddingsAsync(
        float[] queryEmbedding,
        Guid? courseId,
        Guid? lessonId,
        int topK,
        CancellationToken ct = default);
    Task<IReadOnlyList<AiCatalogCourseItem>> GetPublishedCoursesForAiAsync(CancellationToken ct = default);
    Task<IReadOnlyList<AdminAiLessonRagDto>> GetAdminAiLessonRagStatusesAsync(CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, string>> GetAiUserNamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken ct = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
