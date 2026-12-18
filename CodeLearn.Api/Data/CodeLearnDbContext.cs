using CodeLearn.AI.Entities;
using CodeLearn.Analytics.Data;
using CodeLearn.Analytics.DTOs.Admin;
using CodeLearn.Analytics.DTOs.Client;
using CodeLearn.Analytics.Entities;
using CodeLearn.Api.Modules.Notifications.Entities;
using CodeLearn.Identity.Data;
using CodeLearn.Identity.Entities;
using CodeLearn.Judge.Data;
using CodeLearn.Judge.DTOs.Admin;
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
    : DbContext(options), IIdentityDbContext, ILearningDbContext, IJudgeDbContext, IAnalyticsDbContext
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

    public Task<bool> ProblemExistsAsync(Guid problemId, CancellationToken ct = default)
        => Problems.AsNoTracking().AnyAsync(p => p.Id == problemId, ct);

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

    public Task<bool> CategoryExistsAsync(Guid categoryId, CancellationToken ct = default)
        => Categories.AsNoTracking().AnyAsync(c => c.Id == categoryId, ct);

    public Task<string?> GetCategoryNameAsync(Guid categoryId, CancellationToken ct = default)
        => Categories.AsNoTracking().Where(c => c.Id == categoryId).Select(c => c.Name).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, string>> GetCategoryNamesAsync(
        IReadOnlyCollection<Guid> categoryIds,
        CancellationToken ct = default)
    {
        if (categoryIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        return await Categories
            .AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);
    }

    public Task<bool> LessonExistsAsync(Guid lessonId, CancellationToken ct = default)
        => Lessons.AsNoTracking().AnyAsync(l => l.Id == lessonId, ct);

    public async Task<IReadOnlyDictionary<Guid, JudgeUserSummary>> GetUserSummariesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken ct = default)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, JudgeUserSummary>();
        }

        var rows = await Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new JudgeUserSummary(u.Id, u.FullName, u.Email))
            .ToListAsync(ct);

        return rows.ToDictionary(x => x.UserId);
    }

    public async Task<IReadOnlyList<UnlockedBadgeDto>> EvaluateAndUnlockBadgesAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        var earnedBadgeIds = await UserBadges
            .AsNoTracking()
            .Where(ub => ub.UserId == userId)
            .Select(ub => ub.BadgeId)
            .ToListAsync(ct);

        var candidateBadges = await Badges
            .AsNoTracking()
            .Where(b => !earnedBadgeIds.Contains(b.Id))
            .ToListAsync(ct);

        if (candidateBadges.Count == 0)
        {
            return [];
        }

        var solvedPoints = await UserSolvedProblems
            .AsNoTracking()
            .Where(sp => sp.UserId == userId && sp.Problem.LessonId == null)
            .Select(sp => sp.PointsAwarded)
            .ToListAsync(ct);

        var solvedCount = solvedPoints.Count;
        var totalPoints = solvedPoints.Sum();

        var lessonsCompleted = await LessonProgresses
            .AsNoTracking()
            .CountAsync(lp => lp.UserId == userId && lp.IsCompleted, ct);

        var coursesCompleted = await Enrollments
            .AsNoTracking()
            .CountAsync(e => e.UserId == userId && e.CompletedAt != null, ct);

        var now = DateTimeOffset.UtcNow;
        var unlocked = new List<UnlockedBadgeDto>();

        foreach (var badge in candidateBadges)
        {
            var currentValue = badge.CriteriaType switch
            {
                "SolvedCount" => solvedCount,
                "TotalPoints" => totalPoints,
                "LessonsCompleted" => lessonsCompleted,
                "CoursesCompleted" => coursesCompleted,
                _ => 0
            };

            if (currentValue >= badge.CriteriaThreshold)
            {
                UserBadges.Add(new UserBadge
                {
                    UserId = userId,
                    BadgeId = badge.Id,
                    EarnedAt = now
                });
                unlocked.Add(new UnlockedBadgeDto(badge.Id, badge.Code, badge.Name));
            }
        }

        if (unlocked.Count > 0)
        {
            await base.SaveChangesAsync(ct);
        }

        return unlocked;
    }

    public async Task<IReadOnlyList<(Guid BadgeId, string Code, string Name)>> EvaluateAndUnlockBadgesForLearningAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        var unlocked = await EvaluateAndUnlockBadgesAsync(userId, ct);
        return unlocked.Select(b => (b.Id, b.Code, b.Name)).ToList();
    }

    public async Task MarkPracticeLessonsCompletedAsync(
        Guid userId,
        Guid problemId,
        DateTimeOffset completedAt,
        CancellationToken ct = default)
    {
        var practiceLessons = await Lessons
            .AsNoTracking()
            .Where(l => l.LessonType == "Practice" && l.ProblemId == problemId && l.IsPublished)
            .Select(l => new { l.Id, l.Chapter.CourseId })
            .ToListAsync(ct);

        if (practiceLessons.Count == 0)
        {
            return;
        }

        var enrolledCourseIds = (await Enrollments
            .AsNoTracking()
            .Where(e => e.UserId == userId)
            .Select(e => e.CourseId)
            .ToListAsync(ct))
            .ToHashSet();

        var targetLessonIds = practiceLessons
            .Where(l => enrolledCourseIds.Contains(l.CourseId))
            .Select(l => l.Id)
            .ToList();

        if (targetLessonIds.Count == 0)
        {
            return;
        }

        var existingProgresses = await LessonProgresses
            .Where(lp => lp.UserId == userId && targetLessonIds.Contains(lp.LessonId))
            .ToDictionaryAsync(lp => lp.LessonId, ct);

        foreach (var lid in targetLessonIds)
        {
            if (existingProgresses.TryGetValue(lid, out var existing))
            {
                if (!existing.IsCompleted)
                {
                    existing.IsCompleted = true;
                    existing.CompletedAt = completedAt;
                    existing.LastAccessedAt = completedAt;
                }
            }
            else
            {
                LessonProgresses.Add(new LessonProgress
                {
                    UserId = userId,
                    LessonId = lid,
                    IsCompleted = true,
                    CompletedAt = completedAt,
                    LastAccessedAt = completedAt
                });
            }
        }

        await base.SaveChangesAsync(ct);
    }

    private static readonly TimeZoneInfo VietnamTz = TimeZoneInfo.CreateCustomTimeZone(
        "Vietnam",
        TimeSpan.FromHours(7),
        "Vietnam Standard Time",
        "Vietnam Standard Time");

    public async Task<ClientDashboardDto> GetClientDashboardAsync(Guid userId, CancellationToken ct = default)
    {
        var enrolledCourseIds = await Enrollments
            .AsNoTracking()
            .Where(e => e.UserId == userId)
            .OrderByDescending(e => e.EnrolledAt)
            .Select(e => e.CourseId)
            .ToListAsync(ct);

        var completedLessonIds = await LessonProgresses
            .AsNoTracking()
            .Where(lp => lp.UserId == userId && lp.IsCompleted)
            .Select(lp => lp.LessonId)
            .ToListAsync(ct);

        var completedLessonSet = completedLessonIds.ToHashSet();

        var solvedRows = await UserSolvedProblems
            .AsNoTracking()
            .Where(sp => sp.UserId == userId && sp.Problem.LessonId == null)
            .Select(sp => new { sp.ProblemId, sp.PointsAwarded })
            .ToListAsync(ct);

        var solvedSet = solvedRows.Select(x => x.ProblemId).ToHashSet();
        var totalPoints = solvedRows.Sum(x => x.PointsAwarded);

        var submissionStats = await Submissions
            .AsNoTracking()
            .Where(s => s.UserId == userId)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Accepted = g.Count(s => s.Status == "Accepted")
            })
            .FirstOrDefaultAsync(ct);

        var totalSubmissions = submissionStats?.Total ?? 0;
        var acceptedSubmissions = submissionStats?.Accepted ?? 0;
        var acceptedRate = totalSubmissions > 0
            ? Math.Round((acceptedSubmissions * 100.0) / totalSubmissions, 1)
            : 0.0;

        // Xây dựng biểu đồ hoạt động 7 ngày gần nhất theo múi giờ Việt Nam (+07:00).
        var nowVn = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, VietnamTz);
        var startVnDate = nowVn.Date.AddDays(-6);
        var startUtc = new DateTimeOffset(startVnDate, TimeSpan.FromHours(7)).ToUniversalTime();

        var recentCompletions = await LessonProgresses
            .AsNoTracking()
            .Where(lp => lp.UserId == userId && lp.IsCompleted && lp.CompletedAt != null && lp.CompletedAt >= startUtc)
            .Select(lp => lp.CompletedAt!.Value)
            .ToListAsync(ct);

        var recentSubmissions = await Submissions
            .AsNoTracking()
            .Where(s => s.UserId == userId && s.SubmittedAt >= startUtc)
            .Select(s => s.SubmittedAt)
            .ToListAsync(ct);

        var completionByDay = recentCompletions
            .GroupBy(dt => TimeZoneInfo.ConvertTime(dt, VietnamTz).ToString("dd/MM"))
            .ToDictionary(g => g.Key, g => g.Count());

        var submissionByDay = recentSubmissions
            .GroupBy(dt => TimeZoneInfo.ConvertTime(dt, VietnamTz).ToString("dd/MM"))
            .ToDictionary(g => g.Key, g => g.Count());

        var activityChart = Enumerable.Range(0, 7)
            .Select(offset =>
            {
                var label = startVnDate.AddDays(offset).ToString("dd/MM");
                return new ActivityChartPointDto(
                    label,
                    completionByDay.GetValueOrDefault(label, 0),
                    submissionByDay.GetValueOrDefault(label, 0));
            })
            .ToList();

        var topCourseIds = enrolledCourseIds.Take(3).ToList();
        var recentCourses = new List<DashboardRecentCourseDto>();

        if (topCourseIds.Count > 0)
        {
            var courses = await Courses
                .AsNoTracking()
                .Include(c => c.Category)
                .Include(c => c.Chapters)
                    .ThenInclude(ch => ch.Lessons)
                .Where(c => topCourseIds.Contains(c.Id) && c.DeletedAt == null)
                .ToListAsync(ct);

            var courseMap = courses.ToDictionary(c => c.Id);
            foreach (var cid in topCourseIds)
            {
                if (!courseMap.TryGetValue(cid, out var c)) continue;
                var publishedLessonIds = c.Chapters
                    .SelectMany(ch => ch.Lessons)
                    .Where(l => l.IsPublished)
                    .Select(l => l.Id)
                    .ToList();
                var totalLessons = publishedLessonIds.Count;
                var completedInCourse = publishedLessonIds.Count(lid => completedLessonSet.Contains(lid));
                var progress = totalLessons > 0 ? (int)Math.Round((completedInCourse * 100.0) / totalLessons) : 0;

                recentCourses.Add(new DashboardRecentCourseDto(
                    c.Id,
                    c.CategoryId,
                    c.Category.Name,
                    c.Category.Code,
                    c.Code,
                    c.Title,
                    c.Slug,
                    c.Description,
                    c.ThumbnailUrl,
                    c.Level,
                    c.IsPublished,
                    c.Chapters.Count,
                    totalLessons,
                    completedInCourse,
                    progress,
                    true,
                    c.CreatedAt,
                    c.UpdatedAt));
            }
        }

        // Gợi ý tối đa 4 bài tập đã xuất bản trong kho bài tập mà học viên chưa giải xong.
        var recommendedRaw = await Problems
            .AsNoTracking()
            .Where(p => p.IsPublished && p.LessonId == null && !solvedSet.Contains(p.Id))
            .OrderBy(p => p.Difficulty == "Easy" ? 0 : p.Difficulty == "Medium" ? 1 : 2)
            .ThenBy(p => p.Code)
            .Take(4)
            .ToListAsync(ct);

        var recProblemIds = recommendedRaw.Select(p => p.Id).ToList();
        var recCategoryIds = recommendedRaw.Select(p => p.CategoryId).Distinct().ToList();
        var recCategoryNames = await GetCategoryNamesAsync(recCategoryIds, ct);

        var recLangCounts = recProblemIds.Count > 0
            ? await ProblemLanguages
                .AsNoTracking()
                .Where(pl => recProblemIds.Contains(pl.ProblemId))
                .GroupBy(pl => pl.ProblemId)
                .Select(g => new { ProblemId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.ProblemId, x => x.Count, ct)
            : new Dictionary<Guid, int>();

        var recAttemptCounts = recProblemIds.Count > 0
            ? await Submissions
                .AsNoTracking()
                .Where(s => s.UserId == userId && recProblemIds.Contains(s.ProblemId))
                .GroupBy(s => s.ProblemId)
                .Select(g => new { ProblemId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.ProblemId, x => x.Count, ct)
            : new Dictionary<Guid, int>();

        var recommendedProblems = recommendedRaw.Select(p => new DashboardRecommendedProblemDto(
            p.Id,
            p.CategoryId,
            p.LessonId,
            p.Code,
            p.Title,
            p.Slug,
            p.DescriptionMarkdown,
            p.Difficulty,
            p.TimeLimitMs,
            p.MemoryLimitKb,
            p.ProblemType,
            p.SqlInitScript,
            p.AttemptDurationMinutes,
            p.IsPublished,
            p.CreatedBy,
            p.CreatedAt,
            p.UpdatedAt,
            recCategoryNames.GetValueOrDefault(p.CategoryId, "Khác"),
            false,
            recAttemptCounts.GetValueOrDefault(p.Id, 0),
            recLangCounts.GetValueOrDefault(p.Id, 0))).ToList();

        return new ClientDashboardDto(
            enrolledCourseIds.Count,
            completedLessonSet.Count,
            solvedSet.Count,
            totalSubmissions,
            acceptedRate,
            totalPoints,
            activityChart,
            recentCourses,
            recommendedProblems);
    }

    public async Task<IReadOnlyList<LeaderboardEntryDto>> GetLeaderboardRawAsync(
        DateTimeOffset? sinceUtc,
        CancellationToken ct = default)
    {
        var clients = await Users
            .AsNoTracking()
            .Where(u => u.Role == "Client" && !u.IsLocked)
            .Select(u => new { u.Id, u.FullName, u.AvatarUrl })
            .ToListAsync(ct);

        var solvedQuery = UserSolvedProblems
            .AsNoTracking()
            .Where(sp => sp.Problem.LessonId == null);
        if (sinceUtc.HasValue)
        {
            solvedQuery = solvedQuery.Where(sp => sp.SolvedAt >= sinceUtc.Value);
        }

        var solvedRows = await solvedQuery
            .Select(sp => new { sp.UserId, sp.PointsAwarded })
            .ToListAsync(ct);

        var solvedByUser = solvedRows
            .GroupBy(x => x.UserId)
            .ToDictionary(
                g => g.Key,
                g => new
                {
                    SolvedCount = g.Count(),
                    TotalPoints = g.Sum(x => x.PointsAwarded)
                });

        var subQuery = Submissions
            .AsNoTracking()
            .Where(s => s.Status == "Accepted" && s.Problem.LessonId == null);
        if (sinceUtc.HasValue)
        {
            subQuery = subQuery.Where(s => s.SubmittedAt >= sinceUtc.Value);
        }

        var acceptedByUser = await subQuery
            .GroupBy(s => s.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);

        var ordered = clients
            .Select(u =>
            {
                var s = solvedByUser.GetValueOrDefault(u.Id);
                return new
                {
                    u.Id,
                    u.FullName,
                    u.AvatarUrl,
                    SolvedCount = s?.SolvedCount ?? 0,
                    TotalPoints = s?.TotalPoints ?? 0,
                    AcceptedCount = acceptedByUser.GetValueOrDefault(u.Id, 0)
                };
            })
            .OrderByDescending(x => x.TotalPoints)
            .ThenByDescending(x => x.SolvedCount)
            .ThenByDescending(x => x.AcceptedCount)
            .ThenBy(x => x.FullName)
            .ToList();

        return ordered
            .Select((x, idx) => new LeaderboardEntryDto(
                idx + 1,
                x.Id,
                x.FullName,
                x.AvatarUrl,
                x.SolvedCount,
                x.TotalPoints,
                x.AcceptedCount,
                false))
            .ToList();
    }

    public async Task<PublicLearnerProfileDto?> GetPublicLearnerProfileAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId && u.Role == "Client" && !u.IsLocked, ct);

        if (user is null)
        {
            return null;
        }

        var leaderboard = await GetLeaderboardRawAsync(null, ct);
        var rank = leaderboard.FirstOrDefault(x => x.UserId == userId)?.Rank ?? 0;

        var solvedProfileRows = await UserSolvedProblems
            .AsNoTracking()
            .Where(sp => sp.UserId == userId && sp.Problem.LessonId == null)
            .Select(sp => new { sp.Problem.Difficulty, sp.PointsAwarded })
            .ToListAsync(ct);

        var easy = solvedProfileRows.Count(d => d.Difficulty == "Easy");
        var medium = solvedProfileRows.Count(d => d.Difficulty == "Medium");
        var hard = solvedProfileRows.Count(d => d.Difficulty == "Hard");
        var totalPoints = solvedProfileRows.Sum(x => x.PointsAwarded);

        var subStats = await Submissions
            .AsNoTracking()
            .Where(s => s.UserId == userId)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Accepted = g.Count(s => s.Status == "Accepted")
            })
            .FirstOrDefaultAsync(ct);

        var totalSubs = subStats?.Total ?? 0;
        var acceptedSubs = subStats?.Accepted ?? 0;
        var acceptedRate = totalSubs > 0 ? (int)Math.Round((acceptedSubs * 100.0) / totalSubs) : 0;

        var snapshot = await GetLearnerProgressSnapshotAsync(userId, ct);
        var enrolledCount = await Enrollments.AsNoTracking().CountAsync(e => e.UserId == userId, ct);
        var totalBadgesCount = await Badges.AsNoTracking().CountAsync(ct);

        var earnedBadges = await UserBadges
            .AsNoTracking()
            .Where(ub => ub.UserId == userId)
            .OrderByDescending(ub => ub.EarnedAt)
            .Select(ub => new EarnedBadgeSummaryDto(
                ub.Badge.Id,
                ub.Badge.Code,
                ub.Badge.Name,
                ub.Badge.IconUrl))
            .ToListAsync(ct);

        var categories = await Categories
            .AsNoTracking()
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Code, c.Name })
            .ToListAsync(ct);

        var lessonCountByCategory = await LessonProgresses
            .AsNoTracking()
            .Where(lp => lp.UserId == userId && lp.IsCompleted && lp.Lesson.Chapter.Course.DeletedAt == null)
            .GroupBy(lp => lp.Lesson.Chapter.Course.CategoryId)
            .Select(g => new { CategoryId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CategoryId, x => x.Count, ct);

        var problemCountByCategory = await UserSolvedProblems
            .AsNoTracking()
            .Where(sp => sp.UserId == userId && sp.Problem.LessonId == null)
            .GroupBy(sp => sp.Problem.CategoryId)
            .Select(g => new { CategoryId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CategoryId, x => x.Count, ct);

        var categorySkills = categories
            .Select(c => new CategorySkillDto(
                c.Code,
                c.Name,
                lessonCountByCategory.GetValueOrDefault(c.Id, 0),
                problemCountByCategory.GetValueOrDefault(c.Id, 0)))
            .ToList();

        var completedCourses = await Enrollments
            .AsNoTracking()
            .Where(e => e.UserId == userId && e.CompletedAt != null && e.Course.DeletedAt == null)
            .OrderByDescending(e => e.CompletedAt)
            .Select(e => new CompletedCourseSummaryDto(
                e.CourseId,
                e.Course.Code,
                e.Course.Title,
                e.Course.Category.Name,
                e.Course.Level,
                e.CompletedAt!.Value))
            .ToListAsync(ct);

        var participantContests = await ContestParticipants
            .AsNoTracking()
            .Where(cp => cp.UserId == userId && cp.Contest.IsPublished)
            .OrderByDescending(cp => cp.Contest.StartAt)
            .Take(10)
            .Select(cp => new
            {
                cp.ContestId,
                cp.Contest.Code,
                cp.Contest.Title,
                cp.Contest.StartAt,
                cp.Contest.EndAt,
                TotalProblems = cp.Contest.Problems.Count
            })
            .ToListAsync(ct);

        var recentContests = new List<RecentContestSummaryDto>(participantContests.Count);
        if (participantContests.Count > 0)
        {
            var contestIds = participantContests.Select(c => c.ContestId).ToList();
            var contestProblems = await ContestProblems
                .AsNoTracking()
                .Where(cp => contestIds.Contains(cp.ContestId))
                .Select(cp => new { cp.ContestId, cp.ProblemId, cp.Points })
                .ToListAsync(ct);

            var allContestProblemIds = contestProblems.Select(cp => cp.ProblemId).Distinct().ToList();
            var minStartAt = participantContests.Min(c => c.StartAt);
            var maxEndAt = participantContests.Max(c => c.EndAt);

            var acceptedContestSubs = allContestProblemIds.Count > 0
                ? await Submissions
                    .AsNoTracking()
                    .Where(s => s.UserId == userId
                        && s.Status == "Accepted"
                        && allContestProblemIds.Contains(s.ProblemId)
                        && s.SubmittedAt >= minStartAt
                        && s.SubmittedAt <= maxEndAt)
                    .Select(s => new { s.ProblemId, s.SubmittedAt })
                    .ToListAsync(ct)
                : [];

            var problemsByContest = contestProblems
                .GroupBy(cp => cp.ContestId)
                .ToDictionary(g => g.Key, g => g.ToList());

            foreach (var c in participantContests)
            {
                var cProblems = problemsByContest.GetValueOrDefault(c.ContestId);
                if (cProblems is null || cProblems.Count == 0)
                {
                    recentContests.Add(new RecentContestSummaryDto(
                        c.ContestId, c.Code, c.Title, c.StartAt, 0, c.TotalProblems, 0));
                    continue;
                }

                var solvedProblemIds = acceptedContestSubs
                    .Where(s => s.SubmittedAt >= c.StartAt && s.SubmittedAt <= c.EndAt)
                    .Select(s => s.ProblemId)
                    .ToHashSet();

                var solvedInContest = cProblems.Where(p => solvedProblemIds.Contains(p.ProblemId)).ToList();
                recentContests.Add(new RecentContestSummaryDto(
                    c.ContestId,
                    c.Code,
                    c.Title,
                    c.StartAt,
                    solvedInContest.Count,
                    c.TotalProblems,
                    solvedInContest.Sum(p => p.Points)));
            }
        }

        return new PublicLearnerProfileDto(
            user.Id,
            user.FullName,
            user.AvatarUrl,
            user.Bio,
            user.CreatedAt,
            rank,
            totalPoints,
            solvedProfileRows.Count,
            acceptedSubs,
            totalSubs,
            acceptedRate,
            new SolvedByDifficultyDto(easy, medium, hard),
            snapshot.CompletedLessonsCount,
            snapshot.CompletedCoursesCount,
            enrolledCount,
            totalBadgesCount,
            earnedBadges,
            categorySkills,
            completedCourses,
            recentContests);
    }

    public async Task<ActivityHeatmapDto?> GetActivityHeatmapAsync(
        Guid userId,
        int days,
        bool requirePublicClient,
        CancellationToken ct = default)
    {
        if (requirePublicClient)
        {
            var isPublicClient = await Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == userId && u.Role == "Client" && !u.IsLocked, ct);

            if (!isPublicClient)
            {
                return null;
            }
        }

        // Load full activity timestamps so streak calculation is never truncated by the heatmap window.
        var lessonTimestamps = await LessonProgresses
            .AsNoTracking()
            .Where(lp => lp.UserId == userId && lp.IsCompleted && lp.CompletedAt != null)
            .Select(lp => lp.CompletedAt!.Value)
            .ToListAsync(ct);

        var submissionTimestamps = await Submissions
            .AsNoTracking()
            .Where(s => s.UserId == userId)
            .Select(s => s.SubmittedAt)
            .ToListAsync(ct);

        var lessonsByDate = new Dictionary<DateOnly, int>();
        var subsByDate = new Dictionary<DateOnly, int>();
        var activeDates = new SortedSet<DateOnly>();

        foreach (var ts in lessonTimestamps)
        {
            var dateVn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ts, VietnamTz).DateTime);
            lessonsByDate[dateVn] = lessonsByDate.GetValueOrDefault(dateVn) + 1;
            activeDates.Add(dateVn);
        }

        foreach (var ts in submissionTimestamps)
        {
            var dateVn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ts, VietnamTz).DateTime);
            subsByDate[dateVn] = subsByDate.GetValueOrDefault(dateVn) + 1;
            activeDates.Add(dateVn);
        }

        var todayVn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, VietnamTz).DateTime);
        var isActiveToday = activeDates.Contains(todayVn);

        // Keep the active streak alive until the end of today (UTC+07:00) if yesterday had activity.
        var currentStreak = 0;
        var streakCursor = isActiveToday ? todayVn : todayVn.AddDays(-1);
        while (activeDates.Contains(streakCursor))
        {
            currentStreak++;
            streakCursor = streakCursor.AddDays(-1);
        }

        var longestStreak = 0;
        var runningStreak = 0;
        DateOnly? prevDate = null;
        foreach (var d in activeDates)
        {
            runningStreak = prevDate.HasValue && d == prevDate.Value.AddDays(1)
                ? runningStreak + 1
                : 1;
            if (runningStreak > longestStreak)
            {
                longestStreak = runningStreak;
            }
            prevDate = d;
        }

        var startDay = todayVn.AddDays(-(days - 1));
        var heatmapDays = new List<ActivityHeatmapDayDto>(days);
        var totalActiveDays = 0;
        var totalActivities = 0;

        for (var offset = 0; offset < days; offset++)
        {
            var day = startDay.AddDays(offset);
            var lessons = lessonsByDate.GetValueOrDefault(day);
            var subs = subsByDate.GetValueOrDefault(day);
            var total = lessons + subs;
            var level = total switch
            {
                0 => 0,
                <= 2 => 1,
                <= 5 => 2,
                <= 9 => 3,
                _ => 4
            };

            if (total > 0)
            {
                totalActiveDays++;
                totalActivities += total;
            }

            heatmapDays.Add(new ActivityHeatmapDayDto(
                day.ToString("yyyy-MM-dd"),
                lessons,
                subs,
                total,
                level));
        }

        return new ActivityHeatmapDto(
            currentStreak,
            longestStreak,
            isActiveToday,
            totalActiveDays,
            totalActivities,
            heatmapDays);
    }

    public async Task<LearnerProgressSnapshot> GetLearnerProgressSnapshotAsync(Guid userId, CancellationToken ct = default)
    {
        var solvedSnapshotPoints = await UserSolvedProblems
            .AsNoTracking()
            .Where(sp => sp.UserId == userId && sp.Problem.LessonId == null)
            .Select(sp => sp.PointsAwarded)
            .ToListAsync(ct);

        var lessonsCompleted = await LessonProgresses
            .AsNoTracking()
            .CountAsync(lp => lp.UserId == userId && lp.IsCompleted, ct);

        var coursesCompleted = await Enrollments
            .AsNoTracking()
            .CountAsync(e => e.UserId == userId && e.CompletedAt != null, ct);

        return new LearnerProgressSnapshot(
            solvedSnapshotPoints.Sum(),
            solvedSnapshotPoints.Count,
            lessonsCompleted,
            coursesCompleted);
    }

    public async Task<AdminDashboardDto> GetAdminDashboardAsync(CancellationToken ct = default)
    {
        var totalUsers = await Users.AsNoTracking().CountAsync(ct);
        var totalCourses = await Courses.AsNoTracking().CountAsync(c => c.DeletedAt == null, ct);
        var totalLessons = await Lessons.AsNoTracking().CountAsync(ct);
        var totalProblems = await Problems.AsNoTracking().CountAsync(ct);
        var totalSubmissions = await Submissions.AsNoTracking().CountAsync(ct);
        var totalAiCalls = await AiUsageLogs.AsNoTracking().CountAsync(ct);

        var nowVn = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, VietnamTz);
        var startVnDate = nowVn.Date.AddDays(-6);
        var startUtc = new DateTimeOffset(startVnDate, TimeSpan.FromHours(7)).ToUniversalTime();

        var recentSubs = await Submissions
            .AsNoTracking()
            .Where(s => s.SubmittedAt >= startUtc)
            .Select(s => new { s.SubmittedAt, s.Status })
            .ToListAsync(ct);

        var groupedByDay = recentSubs
            .GroupBy(s => TimeZoneInfo.ConvertTime(s.SubmittedAt, VietnamTz).ToString("dd/MM"))
            .ToDictionary(
                g => g.Key,
                g => new
                {
                    Total = g.Count(),
                    Accepted = g.Count(x => x.Status == "Accepted")
                });

        var submissionsByDay = Enumerable.Range(0, 7)
            .Select(offset =>
            {
                var label = startVnDate.AddDays(offset).ToString("dd/MM");
                var stat = groupedByDay.GetValueOrDefault(label);
                return new SubmissionByDayDto(label, stat?.Total ?? 0, stat?.Accepted ?? 0);
            })
            .ToList();

        var latestRows = await Submissions
            .AsNoTracking()
            .OrderByDescending(s => s.SubmittedAt)
            .Take(8)
            .Select(s => new
            {
                s.Id,
                s.UserId,
                ProblemTitle = s.Problem.Title,
                s.Status,
                s.SubmittedAt
            })
            .ToListAsync(ct);

        var userIds = latestRows.Select(r => r.UserId).Distinct().ToList();
        var userNames = userIds.Count > 0
            ? await Users.AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName, ct)
            : new Dictionary<Guid, string>();

        var recentSubmissions = latestRows
            .Select(r => new RecentSubmissionSummaryDto(
                r.Id,
                userNames.GetValueOrDefault(r.UserId, "Người dùng"),
                r.ProblemTitle,
                r.Status,
                r.SubmittedAt))
            .ToList();

        return new AdminDashboardDto(
            totalUsers,
            totalCourses,
            totalLessons,
            totalProblems,
            totalSubmissions,
            totalAiCalls,
            submissionsByDay,
            recentSubmissions);
    }

    private static int GetDifficultyPoints(string difficulty) => difficulty switch
    {
        "Easy" => 10,
        "Medium" => 20,
        "Hard" => 30,
        _ => 10
    };
}
