using CodeLearn.AI.Data;
using CodeLearn.AI.Entities;
using CodeLearn.Analytics.Data;
using CodeLearn.Analytics.Entities;
using CodeLearn.Api.Modules.Bookmarks.Entities;
using CodeLearn.Api.Modules.Notes.Entities;
using CodeLearn.Api.Modules.Notifications.Entities;
using CodeLearn.CommunityChat.Data;
using CodeLearn.CommunityChat.Entities;
using CodeLearn.Identity.Data;
using CodeLearn.Identity.Entities;
using CodeLearn.Judge.Data;
using CodeLearn.Judge.Entities;
using CodeLearn.Learning.Data;
using CodeLearn.Learning.Entities;
using CodeLearn.Shared.Entities;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Api.Data;

// Gom DbContext về CodeLearn.Api để nạp cấu hình từ cả 5 module, tránh phụ thuộc vòng tròn.
public sealed partial class CodeLearnDbContext(DbContextOptions<CodeLearnDbContext> options)
    : DbContext(options), IIdentityDbContext, ILearningDbContext, IJudgeDbContext, IAnalyticsDbContext, ICommunityChatDbContext, IAiDbContext
{
    // Module Identity
    public DbSet<User> Users => Set<User>();

    // Module Learning
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<Chapter> Chapters => Set<Chapter>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<QuizQuestion> QuizQuestions => Set<QuizQuestion>();
    public DbSet<QuizOption> QuizOptions => Set<QuizOption>();
    public DbSet<QuizAttempt> QuizAttempts => Set<QuizAttempt>();
    public DbSet<LearningResource> LearningResources => Set<LearningResource>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<LessonProgress> LessonProgresses => Set<LessonProgress>();
    public DbSet<CourseReview> CourseReviews => Set<CourseReview>();
    public DbSet<FaqItem> FaqItems => Set<FaqItem>();
    public DbSet<Roadmap> Roadmaps => Set<Roadmap>();
    public DbSet<RoadmapCourse> RoadmapCourses => Set<RoadmapCourse>();

    // Module Judge
    public DbSet<ProgrammingLanguage> ProgrammingLanguages => Set<ProgrammingLanguage>();
    public DbSet<CategoryLanguage> CategoryLanguages => Set<CategoryLanguage>();
    public DbSet<Problem> Problems => Set<Problem>();
    public DbSet<ProblemLanguage> ProblemLanguages => Set<ProblemLanguage>();
    public DbSet<TestCase> TestCases => Set<TestCase>();
    public DbSet<Submission> Submissions => Set<Submission>();
    public DbSet<SubmissionTestResult> SubmissionTestResults => Set<SubmissionTestResult>();
    public DbSet<UserSolvedProblem> UserSolvedProblems => Set<UserSolvedProblem>();
    public DbSet<ProblemAttempt> ProblemAttempts => Set<ProblemAttempt>();
    public DbSet<Contest> Contests => Set<Contest>();
    public DbSet<ContestProblem> ContestProblems => Set<ContestProblem>();
    public DbSet<ContestParticipant> ContestParticipants => Set<ContestParticipant>();
    public DbSet<ContestViolationLog> ContestViolationLogs => Set<ContestViolationLog>();

    // Module AI
    public DbSet<LessonEmbedding> LessonEmbeddings => Set<LessonEmbedding>();
    public DbSet<AiConversation> AiConversations => Set<AiConversation>();
    public DbSet<AiMessage> AiMessages => Set<AiMessage>();
    public DbSet<AiUsageLog> AiUsageLogs => Set<AiUsageLog>();

    // Module Analytics
    public DbSet<Badge> Badges => Set<Badge>();
    public DbSet<UserBadge> UserBadges => Set<UserBadge>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    // Module Notifications
    public DbSet<Notification> Notifications => Set<Notification>();

    // Module Bookmarks
    public DbSet<UserBookmark> UserBookmarks => Set<UserBookmark>();

    // Module Notes
    public DbSet<LessonNote> LessonNotes => Set<LessonNote>();

    // Module CommunityChat
    public DbSet<CommunityChatMember> CommunityChatMembers => Set<CommunityChatMember>();
    public DbSet<CommunityChatMessage> CommunityChatMessages => Set<CommunityChatMessage>();
    public DbSet<CommunityChatReaction> CommunityChatReactions => Set<CommunityChatReaction>();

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
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CommunityChatMember).Assembly);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CodeLearnDbContext).Assembly);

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

        modelBuilder.Entity<Roadmap>()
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

        modelBuilder.Entity<Lesson>()
            .HasOne<Problem>()
            .WithMany()
            .HasForeignKey(x => x.ProblemId)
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

        modelBuilder.Entity<Submission>()
            .HasOne<Contest>()
            .WithMany()
            .HasForeignKey(x => x.ContestId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Submission>()
            .HasIndex(x => x.ContestId);

        modelBuilder.Entity<Contest>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.CreatedBy)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<QuizAttempt>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ContestParticipant>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<UserSolvedProblem>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ProblemAttempt>()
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

        modelBuilder.Entity<Notification>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<UserBookmark>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<LessonNote>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<LessonNote>()
            .HasOne<Lesson>()
            .WithMany()
            .HasForeignKey(x => x.LessonId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<CommunityChatMember>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<CommunityChatMessage>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<CommunityChatMessage>()
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.RemovedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<CommunityChatReaction>()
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
}
