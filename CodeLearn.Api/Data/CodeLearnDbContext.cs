using CodeLearn.AI.Entities;
using CodeLearn.Analytics.Entities;
using CodeLearn.Identity.Data;
using CodeLearn.Identity.Entities;
using CodeLearn.Judge.Entities;
using CodeLearn.Learning.Data;
using CodeLearn.Learning.DTOs.Client;
using CodeLearn.Learning.Entities;
using CodeLearn.Shared.Entities;
using Microsoft.EntityFrameworkCore;
using Pgvector;

namespace CodeLearn.Api.Data;

// Gom DbContext về CodeLearn.Api để nạp cấu hình từ cả 5 module, tránh phụ thuộc vòng tròn.
public sealed class CodeLearnDbContext(DbContextOptions<CodeLearnDbContext> options)
    : DbContext(options), IIdentityDbContext, ILearningDbContext
{
    // Module Identity
    public DbSet<User> Users => Set<User>();

    // Module Learning
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<Chapter> Chapters => Set<Chapter>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<LearningResource> LearningResources => Set<LearningResource>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<LessonProgress> LessonProgresses => Set<LessonProgress>();
    public DbSet<CourseReview> CourseReviews => Set<CourseReview>();
    public DbSet<FaqItem> FaqItems => Set<FaqItem>();

    // Module Judge
    public DbSet<ProgrammingLanguage> ProgrammingLanguages => Set<ProgrammingLanguage>();
    public DbSet<CategoryLanguage> CategoryLanguages => Set<CategoryLanguage>();
    public DbSet<Problem> Problems => Set<Problem>();
    public DbSet<ProblemLanguage> ProblemLanguages => Set<ProblemLanguage>();
    public DbSet<TestCase> TestCases => Set<TestCase>();
    public DbSet<Submission> Submissions => Set<Submission>();
    public DbSet<SubmissionTestResult> SubmissionTestResults => Set<SubmissionTestResult>();
    public DbSet<UserSolvedProblem> UserSolvedProblems => Set<UserSolvedProblem>();

    // Module AI
    public DbSet<LessonEmbedding> LessonEmbeddings => Set<LessonEmbedding>();
    public DbSet<AiConversation> AiConversations => Set<AiConversation>();
    public DbSet<AiMessage> AiMessages => Set<AiMessage>();
    public DbSet<AiUsageLog> AiUsageLogs => Set<AiUsageLog>();

    // Module Analytics
    public DbSet<Badge> Badges => Set<Badge>();
    public DbSet<UserBadge> UserBadges => Set<UserBadge>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Bật extension pgvector để dùng kiểu vector(768) và HNSW index cho RAG.
        modelBuilder.HasPostgresExtension("vector");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(User).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(Category).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ProgrammingLanguage).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LessonEmbedding).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(Badge).Assembly);

        ConfigureCrossModuleRelationships(modelBuilder);
    }

    // Cấu hình các khóa ngoại liên module tại đây để các project con không phải reference chéo nhau.
    private static void ConfigureCrossModuleRelationships(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Course>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.CreatedBy)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Enrollment>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<LessonProgress>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<CourseReview>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<CourseReview>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.AdminRepliedBy)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<CategoryLanguage>()
            .HasOne<Category>()
            .WithMany()
            .HasForeignKey(x => x.CategoryId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Problem>()
            .HasOne<Category>()
            .WithMany()
            .HasForeignKey(x => x.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Problem>()
            .HasOne<Lesson>()
            .WithMany()
            .HasForeignKey(x => x.LessonId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Problem>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.CreatedBy)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Submission>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<UserSolvedProblem>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<LessonEmbedding>()
            .HasOne<Lesson>()
            .WithMany()
            .HasForeignKey(x => x.LessonId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<AiConversation>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<AiConversation>()
            .HasOne<Course>()
            .WithMany()
            .HasForeignKey(x => x.CourseId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<AiConversation>()
            .HasOne<Lesson>()
            .WithMany()
            .HasForeignKey(x => x.LessonId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<AiConversation>()
            .HasOne<Problem>()
            .WithMany()
            .HasForeignKey(x => x.ProblemId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<AiConversation>()
            .HasOne<ProgrammingLanguage>()
            .WithMany()
            .HasForeignKey(x => x.LanguageId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<AiMessage>()
            .HasOne<Submission>()
            .WithMany()
            .HasForeignKey(x => x.SubmissionId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<AiUsageLog>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<UserBadge>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in ChangeTracker.Entries<IAuditableEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedAt == default)
                {
                    entry.Entity.CreatedAt = now;
                }
                entry.Entity.UpdatedAt = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RelatedProblemDto>> GetPublishedRelatedProblemsAsync(
        Guid lessonId,
        CancellationToken ct = default)
    {
        return await Problems
            .AsNoTracking()
            .Where(p => p.LessonId == lessonId && p.IsPublished)
            .OrderBy(p => p.Code)
            .Select(p => new RelatedProblemDto(p.Id, p.Code, p.Title, p.Difficulty))
            .ToListAsync(ct);
    }

    public Task<bool> HasRelatedProblemsAsync(Guid lessonId, CancellationToken ct = default)
        => Problems.AsNoTracking().AnyAsync(p => p.LessonId == lessonId, ct);

    public Task<bool> CategoryHasProblemsAsync(Guid categoryId, CancellationToken ct = default)
        => Problems.AsNoTracking().AnyAsync(p => p.CategoryId == categoryId, ct);

    public async Task<IReadOnlyDictionary<Guid, CodeLearn.Learning.DTOs.Admin.EnrolledLearnerSummary>> GetEnrolledLearnerSummariesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken ct = default)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, CodeLearn.Learning.DTOs.Admin.EnrolledLearnerSummary>();
        }

        var rows = await Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new CodeLearn.Learning.DTOs.Admin.EnrolledLearnerSummary(
                u.Id,
                u.FullName,
                u.Email,
                u.AvatarUrl))
            .ToListAsync(ct);

        return rows.ToDictionary(x => x.UserId);
    }

    public async Task ReplaceLessonEmbeddingsAsync(
        Guid lessonId,
        IReadOnlyList<(int ChunkIndex, string ChunkContent, float[] Embedding)> chunks,
        CancellationToken ct = default)
    {
        // Replace embeddings inside a transaction so existing vectors remain intact if persistence fails.
        await using var tx = await Database.BeginTransactionAsync(ct);

        await LessonEmbeddings
            .Where(e => e.LessonId == lessonId)
            .ExecuteDeleteAsync(ct);

        var now = DateTimeOffset.UtcNow;
        var entities = chunks.Select(c => new LessonEmbedding
        {
            LessonId = lessonId,
            ChunkIndex = c.ChunkIndex,
            ChunkContent = c.ChunkContent,
            Embedding = new Vector(c.Embedding),
            CreatedAt = now
        });

        await LessonEmbeddings.AddRangeAsync(entities, ct);
        await base.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
