using CodeLearn.Analytics.Data;
using CodeLearn.Analytics.DTOs.Admin;
using CodeLearn.Analytics.DTOs.Client;
using CodeLearn.Analytics.Services.Client;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Api.Data;

public sealed partial class CodeLearnDbContext
{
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
            .Where(sp => sp.UserId == userId && sp.Problem.Scope == "Practice")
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

        var completionByDate = await LessonProgresses
            .AsNoTracking()
            .Where(lp => lp.UserId == userId && lp.IsCompleted && lp.CompletedAt != null && lp.CompletedAt >= startUtc)
            .GroupBy(lp => lp.CompletedAt!.Value.AddHours(7).Date)
            .Select(g => new { Day = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Day, x => x.Count, ct);

        var submissionByDate = await Submissions
            .AsNoTracking()
            .Where(s => s.UserId == userId && s.SubmittedAt >= startUtc)
            .GroupBy(s => s.SubmittedAt.AddHours(7).Date)
            .Select(g => new { Day = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Day, x => x.Count, ct);

        var activityChart = Enumerable.Range(0, 7)
            .Select(offset =>
            {
                var date = startVnDate.AddDays(offset);
                return new ActivityChartPointDto(
                    date.ToString("dd/MM"),
                    completionByDate.GetValueOrDefault(date, 0),
                    submissionByDate.GetValueOrDefault(date, 0));
            })
            .ToList();

        var topCourseIds = enrolledCourseIds.Take(3).ToList();
        var recentCourses = new List<DashboardRecentCourseDto>();

        if (topCourseIds.Count > 0)
        {
            // Chỉ lấy thông tin nhẹ của khóa học và danh sách ID bài học, tránh kéo ContentMarkdown.
            var courses = await Courses
                .AsNoTracking()
                .Where(c => topCourseIds.Contains(c.Id))
                .Select(c => new
                {
                    c.Id,
                    c.CategoryId,
                    CategoryName = c.Category.Name,
                    CategoryCode = c.Category.Code,
                    c.Code,
                    c.Title,
                    c.Slug,
                    c.Description,
                    c.ThumbnailUrl,
                    c.Level,
                    c.IsPublished,
                    c.CreatedAt,
                    c.UpdatedAt,
                    ChapterCount = c.Chapters.Count,
                    PublishedLessonIds = c.Chapters
                        .SelectMany(ch => ch.Lessons)
                        .Where(l => l.IsPublished)
                        .Select(l => l.Id)
                        .ToList()
                })
                .ToListAsync(ct);

            var courseMap = courses.ToDictionary(c => c.Id);
            foreach (var cid in topCourseIds)
            {
                if (!courseMap.TryGetValue(cid, out var c)) continue;
                var totalLessons = c.PublishedLessonIds.Count;
                var completedInCourse = c.PublishedLessonIds.Count(lid => completedLessonSet.Contains(lid));
                var progress = totalLessons > 0 ? (int)Math.Round((completedInCourse * 100.0) / totalLessons) : 0;

                recentCourses.Add(new DashboardRecentCourseDto(
                    c.Id,
                    c.CategoryId,
                    c.CategoryName,
                    c.CategoryCode,
                    c.Code,
                    c.Title,
                    c.Slug,
                    c.Description,
                    c.ThumbnailUrl,
                    c.Level,
                    c.IsPublished,
                    c.ChapterCount,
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
            .Where(p => p.IsPublished && p.Scope == "Practice" && !solvedSet.Contains(p.Id))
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
        // Gom nhóm điểm và số bài đã giải ngay dưới PostgreSQL thay vì kéo cả bảng lên RAM.
        var solvedQuery = UserSolvedProblems
            .AsNoTracking()
            .Where(sp => sp.Problem.Scope == "Practice");
        if (sinceUtc.HasValue)
        {
            solvedQuery = solvedQuery.Where(sp => sp.SolvedAt >= sinceUtc.Value);
        }

        var solvedByUser = await solvedQuery
            .GroupBy(sp => sp.UserId)
            .Select(g => new
            {
                UserId = g.Key,
                SolvedCount = g.Count(),
                TotalPoints = g.Sum(x => x.PointsAwarded),
                TotalSolveDurationSeconds = g.Sum(x => x.SolveDurationSeconds ?? 0)
            })
            .ToDictionaryAsync(x => x.UserId, ct);

        var subQuery = Submissions
            .AsNoTracking()
            .Where(s => s.Status == "Accepted" && s.Problem.Scope == "Practice");
        if (sinceUtc.HasValue)
        {
            subQuery = subQuery.Where(s => s.SubmittedAt >= sinceUtc.Value);
        }

        var acceptedByUser = await subQuery
            .GroupBy(s => s.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);

        var clients = await Users
            .AsNoTracking()
            .Where(u => u.Role == "Client" && !u.IsLocked)
            .Select(u => new { u.Id, u.FullName, u.AvatarUrl })
            .ToListAsync(ct);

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
                    TotalSolveDurationSeconds = s?.TotalSolveDurationSeconds ?? 0,
                    AcceptedCount = acceptedByUser.GetValueOrDefault(u.Id, 0)
                };
            })
            .OrderByDescending(x => x.TotalPoints)
            .ThenByDescending(x => x.SolvedCount)
            .ThenBy(x => x.TotalSolveDurationSeconds > 0 ? x.TotalSolveDurationSeconds : int.MaxValue)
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
                false,
                x.TotalSolveDurationSeconds > 0 ? x.TotalSolveDurationSeconds : null))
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

        var solvedProfileRows = await UserSolvedProblems
            .AsNoTracking()
            .Where(sp => sp.UserId == userId && sp.Problem.Scope == "Practice")
            .Select(sp => new { sp.Problem.Difficulty, sp.PointsAwarded })
            .ToListAsync(ct);

        var easy = solvedProfileRows.Count(d => d.Difficulty == "Easy");
        var medium = solvedProfileRows.Count(d => d.Difficulty == "Medium");
        var hard = solvedProfileRows.Count(d => d.Difficulty == "Hard");
        var totalPoints = solvedProfileRows.Sum(x => x.PointsAwarded);
        var solvedCount = solvedProfileRows.Count;

        var subStats = await Submissions
            .AsNoTracking()
            .Where(s => s.UserId == userId)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Accepted = g.Count(s => s.Status == "Accepted"),
                AcceptedIndependent = g.Count(s => s.Status == "Accepted" && s.Problem.Scope == "Practice")
            })
            .FirstOrDefaultAsync(ct);

        var totalSubs = subStats?.Total ?? 0;
        var acceptedSubs = subStats?.Accepted ?? 0;
        var acceptedIndependentSubs = subStats?.AcceptedIndependent ?? 0;
        var acceptedRate = totalSubs > 0 ? (int)Math.Round((acceptedSubs * 100.0) / totalSubs) : 0;

        // Tính thứ hạng bằng câu query SQL riêng, không gọi lại toàn bộ bảng xếp hạng.
        var rank = await ComputeLearnerRankAsync(
            userId,
            user.FullName,
            totalPoints,
            solvedCount,
            acceptedIndependentSubs,
            ct);

        var lessonsCompleted = await LessonProgresses
            .AsNoTracking()
            .CountAsync(lp => lp.UserId == userId && lp.IsCompleted, ct);

        var coursesCompleted = await Enrollments
            .AsNoTracking()
            .CountAsync(e => e.UserId == userId && e.CompletedAt != null, ct);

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
            .Where(lp => lp.UserId == userId && lp.IsCompleted)
            .GroupBy(lp => lp.Lesson.Chapter.Course.CategoryId)
            .Select(g => new { CategoryId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CategoryId, x => x.Count, ct);

        var problemCountByCategory = await UserSolvedProblems
            .AsNoTracking()
            .Where(sp => sp.UserId == userId && sp.Problem.Scope == "Practice")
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
            .Where(e => e.UserId == userId && e.CompletedAt != null)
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
            solvedCount,
            acceptedSubs,
            totalSubs,
            acceptedRate,
            new SolvedByDifficultyDto(easy, medium, hard),
            lessonsCompleted,
            coursesCompleted,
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

        // Gom theo ngày giờ Việt Nam (UTC+7) ngay trên PostgreSQL để mỗi ngày có hoạt động chỉ trả về 1 dòng.
        var lessonGroups = await LessonProgresses
            .AsNoTracking()
            .Where(lp => lp.UserId == userId && lp.IsCompleted && lp.CompletedAt != null)
            .GroupBy(lp => lp.CompletedAt!.Value.AddHours(7).Date)
            .Select(g => new { Day = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var subGroups = await Submissions
            .AsNoTracking()
            .Where(s => s.UserId == userId)
            .GroupBy(s => s.SubmittedAt.AddHours(7).Date)
            .Select(g => new { Day = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var lessonsByDate = lessonGroups.ToDictionary(x => DateOnly.FromDateTime(x.Day), x => x.Count);
        var subsByDate = subGroups.ToDictionary(x => DateOnly.FromDateTime(x.Day), x => x.Count);
        var todayVn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, VietnamTz).DateTime);

        return ActivityHeatmapCalculator.Build(lessonsByDate, subsByDate, todayVn, days);
    }

    public async Task<LearnerProgressSnapshot> GetLearnerProgressSnapshotAsync(Guid userId, CancellationToken ct = default)
    {
        var solvedAgg = await UserSolvedProblems
            .AsNoTracking()
            .Where(sp => sp.UserId == userId && sp.Problem.Scope == "Practice")
            .GroupBy(_ => 1)
            .Select(g => new { Points = g.Sum(x => x.PointsAwarded), Count = g.Count() })
            .FirstOrDefaultAsync(ct);

        var lessonsCompleted = await LessonProgresses
            .AsNoTracking()
            .CountAsync(lp => lp.UserId == userId && lp.IsCompleted, ct);

        var coursesCompleted = await Enrollments
            .AsNoTracking()
            .CountAsync(e => e.UserId == userId && e.CompletedAt != null, ct);

        return new LearnerProgressSnapshot(
            solvedAgg?.Points ?? 0,
            solvedAgg?.Count ?? 0,
            lessonsCompleted,
            coursesCompleted);
    }

    public async Task<AdminDashboardDto> GetAdminDashboardAsync(CancellationToken ct = default)
    {
        var totalUsers = await Users.AsNoTracking().CountAsync(ct);
        var totalCourses = await Courses.AsNoTracking().CountAsync(ct);
        var totalLessons = await Lessons.AsNoTracking().CountAsync(ct);
        var totalProblems = await Problems.AsNoTracking().CountAsync(ct);
        var totalSubmissions = await Submissions.AsNoTracking().CountAsync(ct);
        var totalAiCalls = await AiUsageLogs.AsNoTracking().CountAsync(ct);

        var nowVn = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, VietnamTz);
        var startVnDate = nowVn.Date.AddDays(-6);
        var startUtc = new DateTimeOffset(startVnDate, TimeSpan.FromHours(7)).ToUniversalTime();

        // Gom bài nộp 7 ngày gần nhất theo ngày giờ Việt Nam trực tiếp ở PostgreSQL.
        var groupedByDay = await Submissions
            .AsNoTracking()
            .Where(s => s.SubmittedAt >= startUtc)
            .GroupBy(s => s.SubmittedAt.AddHours(7).Date)
            .Select(g => new
            {
                Day = g.Key,
                Total = g.Count(),
                Accepted = g.Count(x => x.Status == "Accepted")
            })
            .ToDictionaryAsync(x => x.Day, ct);

        var submissionsByDay = Enumerable.Range(0, 7)
            .Select(offset =>
            {
                var date = startVnDate.AddDays(offset);
                var stat = groupedByDay.GetValueOrDefault(date);
                return new SubmissionByDayDto(date.ToString("dd/MM"), stat?.Total ?? 0, stat?.Accepted ?? 0);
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

    private async Task<int> ComputeLearnerRankAsync(
        Guid userId,
        string fullName,
        int targetPoints,
        int targetSolved,
        int targetAccepted,
        CancellationToken ct)
    {
        // Đếm số học viên đang hoạt động có điểm hoặc tiêu chí phụ cao hơn user hiện tại.
        var higherCount = await Users
            .AsNoTracking()
            .Where(u => u.Role == "Client" && !u.IsLocked && u.Id != userId)
            .Select(u => new
            {
                u.FullName,
                Points = UserSolvedProblems
                    .Where(sp => sp.UserId == u.Id && sp.Problem.Scope == "Practice")
                    .Sum(sp => (int?)sp.PointsAwarded) ?? 0,
                Solved = UserSolvedProblems
                    .Count(sp => sp.UserId == u.Id && sp.Problem.Scope == "Practice"),
                Accepted = Submissions
                    .Count(s => s.UserId == u.Id && s.Status == "Accepted" && s.Problem.Scope == "Practice")
            })
            .CountAsync(x =>
                x.Points > targetPoints
                || (x.Points == targetPoints && x.Solved > targetSolved)
                || (x.Points == targetPoints && x.Solved == targetSolved && x.Accepted > targetAccepted)
                || (x.Points == targetPoints && x.Solved == targetSolved && x.Accepted == targetAccepted
                    && string.Compare(x.FullName, fullName) < 0),
                ct);

        return higherCount + 1;
    }
}
