using System.Security.Cryptography;
using System.Text.Json;
using CodeLearn.Judge.Data;
using CodeLearn.Judge.DTOs.Contest;
using CodeLearn.Judge.Entities;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Notifications;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CodeLearn.Judge.Services.Contest;

public sealed class ContestService(
    IJudgeDbContext db,
    INotificationDispatcher notificationDispatcher,
    IRedisCacheService cache) : IContestService
{
    private static readonly TimeSpan StandingsCacheTtl = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan PublishedContestsCacheTtl = TimeSpan.FromSeconds(30);

    private static readonly HashSet<string> NonPenalizedStatuses = new(StringComparer.Ordinal)
    {
        "Pending",
        "Running",
        "System Error",
        "Accepted"
    };

    public Task<IReadOnlyList<ContestSummaryDto>> GetPublishedContestsAsync(
        Guid? currentUserId,
        CancellationToken ct = default)
        => LoadContestsAsync(publishedOnly: true, currentUserId, ct);

    public async Task<ContestSummaryDto> GetContestDetailAsync(
        Guid contestId,
        Guid? currentUserId,
        CancellationToken ct = default)
    {
        var list = await LoadContestsAsync(publishedOnly: true, currentUserId, ct, contestId);
        return list.FirstOrDefault()
            ?? throw new NotFoundException("Không tìm thấy kỳ thi.", "CONTEST_NOT_FOUND");
    }

    public async Task RegisterAsync(Guid userId, Guid contestId, CancellationToken ct = default)
    {
        var contest = await db.Contests
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == contestId && c.IsPublished, ct)
            ?? throw new NotFoundException("Không tìm thấy kỳ thi.", "CONTEST_NOT_FOUND");

        var now = DateTimeOffset.UtcNow;
        if (now > contest.EndAt)
        {
            throw new AppException("Kỳ thi đã kết thúc, không thể đăng ký tham gia.", 400, "CONTEST_ENDED");
        }

        var exists = await db.ContestParticipants
            .AsNoTracking()
            .AnyAsync(p => p.ContestId == contestId && p.UserId == userId, ct);

        if (exists)
        {
            return;
        }

        db.ContestParticipants.Add(new ContestParticipant
        {
            ContestId = contestId,
            UserId = userId,
            RegisteredAt = now
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Request đăng ký song song khác đã ghi thành công trước đó.
            return;
        }

        await cache.DeleteAsync(RedisCacheKeys.PublishedContests);
        await cache.DeleteAsync(RedisCacheKeys.ContestStandings(contestId));

        await notificationDispatcher.DispatchAsync(new NotificationMessage(
            userId,
            NotificationCategories.Exercise,
            $"Đăng ký kỳ thi thành công: {contest.Title}",
            $"Bạn đã ghi danh vào kỳ thi {contest.Code}. Hãy chuẩn bị sẵn sàng trước giờ thi!",
            $"/app/contests/{contest.Id}"), ct);
    }

    public async Task<ContestStandingsDto> GetStandingsAsync(
        Guid contestId,
        Guid? currentUserId,
        CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var cacheKey = RedisCacheKeys.ContestStandings(contestId);
        var cachedJson = await cache.GetAsync(cacheKey);
        if (!string.IsNullOrEmpty(cachedJson))
        {
            var cached = JsonSerializer.Deserialize<ContestStandingsDto>(cachedJson);
            if (cached is not null && !(now >= cached.StartAt && cached.Problems.Count == 0))
            {
                if (!currentUserId.HasValue)
                {
                    return cached;
                }

                var personalizedRows = cached.Rows
                    .Select(r => r with { IsCurrentUser = r.UserId == currentUserId.Value })
                    .ToList();
                return cached with
                {
                    Status = ComputeStatus(cached.StartAt, cached.EndAt, now),
                    Rows = personalizedRows
                };
            }
        }

        var contest = await db.Contests
            .AsNoTracking()
            .Where(c => c.Id == contestId && c.IsPublished)
            .Select(c => new
            {
                c.Id,
                c.Code,
                c.Title,
                c.StartAt,
                c.EndAt,
                c.PenaltyMinutes,
                Problems = c.Problems
                    .OrderBy(cp => cp.OrderIndex)
                    .Select(cp => new ContestProblemItemDto(
                        cp.ProblemId,
                        cp.Label,
                        cp.OrderIndex,
                        cp.Points,
                        cp.Problem.Code,
                        cp.Problem.Title,
                        cp.Problem.Difficulty,
                        "Untouched",
                        0,
                        null))
                    .ToList()
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy kỳ thi.", "CONTEST_NOT_FOUND");

        var visibleProblems = now < contest.StartAt
            ? new List<ContestProblemItemDto>()
            : contest.Problems;

        var participantIds = await db.ContestParticipants
            .AsNoTracking()
            .Where(p => p.ContestId == contestId)
            .Select(p => p.UserId)
            .ToListAsync(ct);

        var submissions = now < contest.StartAt
            ? []
            : await db.Submissions
                .AsNoTracking()
                .Where(s =>
                    s.ContestId == contestId &&
                    s.SubmittedAt >= contest.StartAt &&
                    s.SubmittedAt <= contest.EndAt)
                .OrderBy(s => s.SubmittedAt)
                .Select(s => new
                {
                    s.UserId,
                    s.ProblemId,
                    s.Status,
                    s.SubmittedAt
                })
                .ToListAsync(ct);

        var allUserIds = participantIds
            .Concat(submissions.Select(s => s.UserId))
            .Distinct()
            .ToList();

        var userSummaries = await db.GetUserSummariesAsync(allUserIds, ct);

        var subsByUser = submissions
            .GroupBy(s => s.UserId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var rawRows = new List<RawStandingRow>(allUserIds.Count);

        foreach (var uid in allUserIds)
        {
            var userSubs = subsByUser.GetValueOrDefault(uid);
            var solvedCount = 0;
            var totalPenalty = 0;
            var lastAcMinutes = 0;
            var cells = new List<ContestStandingProblemCellDto>(visibleProblems.Count);

            foreach (var p in visibleProblems)
            {
                var pSubs = userSubs?.Where(s => s.ProblemId == p.ProblemId).ToList();
                if (pSubs is null || pSubs.Count == 0)
                {
                    cells.Add(new ContestStandingProblemCellDto(p.ProblemId, p.Label, false, null, 0, 0));
                    continue;
                }

                var firstAc = pSubs.FirstOrDefault(s => s.Status == "Accepted");
                if (firstAc is not null)
                {
                    var acMinutes = Math.Max(0, (int)Math.Floor((firstAc.SubmittedAt - contest.StartAt).TotalMinutes));
                    var wrongBeforeAc = pSubs.Count(s =>
                        s.SubmittedAt < firstAc.SubmittedAt &&
                        !NonPenalizedStatuses.Contains(s.Status));
                    var problemPenalty = acMinutes + wrongBeforeAc * contest.PenaltyMinutes;

                    solvedCount++;
                    totalPenalty += problemPenalty;
                    if (acMinutes > lastAcMinutes)
                    {
                        lastAcMinutes = acMinutes;
                    }

                    cells.Add(new ContestStandingProblemCellDto(
                        p.ProblemId,
                        p.Label,
                        true,
                        acMinutes,
                        wrongBeforeAc,
                        problemPenalty));
                }
                else
                {
                    var wrongCount = pSubs.Count(s => !NonPenalizedStatuses.Contains(s.Status));
                    cells.Add(new ContestStandingProblemCellDto(
                        p.ProblemId,
                        p.Label,
                        false,
                        null,
                        wrongCount,
                        0));
                }
            }

            var fullName = userSummaries.TryGetValue(uid, out var summary)
                ? summary.FullName
                : "Học viên";

            rawRows.Add(new RawStandingRow(uid, fullName, solvedCount, totalPenalty, lastAcMinutes, cells));
        }

        var baseOrdered = RankStandings(rawRows, currentUserId: null);

        var baseStandings = new ContestStandingsDto(
            contest.Id,
            contest.Code,
            contest.Title,
            ComputeStatus(contest.StartAt, contest.EndAt, now),
            contest.PenaltyMinutes,
            contest.StartAt,
            contest.EndAt,
            visibleProblems,
            baseOrdered);

        await cache.SetAsync(cacheKey, JsonSerializer.Serialize(baseStandings), StandingsCacheTtl);

        if (!currentUserId.HasValue)
        {
            return baseStandings;
        }

        return baseStandings with
        {
            Rows = baseOrdered
                .Select(r => r with { IsCurrentUser = r.UserId == currentUserId.Value })
                .ToList()
        };
    }

    public Task<IReadOnlyList<ContestSummaryDto>> GetAdminContestsAsync(CancellationToken ct = default)
        => LoadContestsAsync(publishedOnly: false, currentUserId: null, ct);

    public async Task<ContestSummaryDto> CreateContestAsync(
        Guid adminUserId,
        UpsertContestRequest request,
        CancellationToken ct = default)
    {
        var (title, description, penaltyMinutes, orderedProblems) = await ValidateRequestAsync(request, ct);

        var contest = new Entities.Contest
        {
            Id = Guid.NewGuid(),
            Code = await GenerateContestCodeAsync(ct),
            Title = title,
            Description = description,
            StartAt = request.StartAt.ToUniversalTime(),
            EndAt = request.EndAt.ToUniversalTime(),
            PenaltyMinutes = penaltyMinutes,
            IsPublished = request.IsPublished,
            RequireProctoring = request.RequireProctoring,
            MaxViolations = Math.Clamp(request.MaxViolations, 1, 20),
            CreatedBy = adminUserId
        };

        for (var i = 0; i < orderedProblems.Count; i++)
        {
            contest.Problems.Add(new ContestProblem
            {
                ContestId = contest.Id,
                ProblemId = orderedProblems[i].ProblemId,
                Label = IndexToLabel(i),
                OrderIndex = i + 1,
                Points = orderedProblems[i].Points
            });
        }

        db.Contests.Add(contest);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            contest.Code = $"CT-{RandomNumberGenerator.GetHexString(6)}";
            await db.SaveChangesAsync(ct);
        }

        await cache.DeleteAsync(RedisCacheKeys.PublishedContests);
        var list = await LoadContestsAsync(publishedOnly: false, currentUserId: null, ct, contest.Id);
        return list.First();
    }

    public async Task<ContestSummaryDto> UpdateContestAsync(
        Guid contestId,
        UpsertContestRequest request,
        CancellationToken ct = default)
    {
        var contest = await db.Contests
            .FirstOrDefaultAsync(c => c.Id == contestId, ct)
            ?? throw new NotFoundException("Không tìm thấy kỳ thi.", "CONTEST_NOT_FOUND");

        var (title, description, penaltyMinutes, orderedProblems) = await ValidateRequestAsync(request, ct);
        var requestedStartAt = request.StartAt.ToUniversalTime();
        var requestedEndAt = request.EndAt.ToUniversalTime();
        var now = DateTimeOffset.UtcNow;

        if (now >= contest.StartAt)
        {
            var existingProblems = await db.ContestProblems
                .AsNoTracking()
                .Where(cp => cp.ContestId == contestId)
                .OrderBy(cp => cp.OrderIndex)
                .Select(cp => new { cp.ProblemId, cp.Points })
                .ToListAsync(ct);

            var problemsChanged = existingProblems.Count != orderedProblems.Count ||
                existingProblems.Zip(orderedProblems).Any(pair =>
                    pair.First.ProblemId != pair.Second.ProblemId || pair.First.Points != pair.Second.Points);

            if (requestedStartAt != contest.StartAt ||
                penaltyMinutes != contest.PenaltyMinutes ||
                problemsChanged)
            {
                throw new ConflictException(
                    "Kỳ thi đã bắt đầu, không thể thay đổi thời điểm bắt đầu, luật phạt hoặc danh sách bài tập.",
                    "CONTEST_ALREADY_STARTED");
            }

            if (now > contest.EndAt && requestedEndAt != contest.EndAt)
            {
                throw new ConflictException(
                    "Kỳ thi đã kết thúc, không thể thay đổi thời điểm kết thúc.",
                    "CONTEST_ENDED");
            }

            contest.Title = title;
            contest.Description = description;
            contest.EndAt = requestedEndAt;
            contest.IsPublished = request.IsPublished;
            contest.RequireProctoring = request.RequireProctoring;
            contest.MaxViolations = Math.Clamp(request.MaxViolations, 1, 20);
            await db.SaveChangesAsync(ct);
            await cache.DeleteAsync(RedisCacheKeys.PublishedContests);
            await cache.DeleteAsync(RedisCacheKeys.ContestStandings(contestId));

            var updatedList = await LoadContestsAsync(publishedOnly: false, currentUserId: null, ct, contestId);
            return updatedList.First();
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        contest.Title = title;
        contest.Description = description;
        contest.StartAt = requestedStartAt;
        contest.EndAt = requestedEndAt;
        contest.PenaltyMinutes = penaltyMinutes;
        contest.IsPublished = request.IsPublished;
        contest.RequireProctoring = request.RequireProctoring;
        contest.MaxViolations = Math.Clamp(request.MaxViolations, 1, 20);

        await db.ContestProblems
            .Where(cp => cp.ContestId == contestId)
            .ExecuteDeleteAsync(ct);

        var newProblems = orderedProblems.Select((p, idx) => new ContestProblem
        {
            ContestId = contestId,
            ProblemId = p.ProblemId,
            Label = IndexToLabel(idx),
            OrderIndex = idx + 1,
            Points = p.Points
        });

        await db.ContestProblems.AddRangeAsync(newProblems, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await cache.DeleteAsync(RedisCacheKeys.PublishedContests);
        await cache.DeleteAsync(RedisCacheKeys.ContestStandings(contestId));

        var list = await LoadContestsAsync(publishedOnly: false, currentUserId: null, ct, contestId);
        return list.First();
    }

    public async Task DeleteContestAsync(Guid contestId, CancellationToken ct = default)
    {
        var exists = await db.Contests
            .AsNoTracking()
            .AnyAsync(c => c.Id == contestId, ct);

        if (!exists)
        {
            throw new NotFoundException("Không tìm thấy kỳ thi.", "CONTEST_NOT_FOUND");
        }

        var hasParticipants = await db.ContestParticipants
            .AsNoTracking()
            .AnyAsync(p => p.ContestId == contestId, ct);

        var hasSubmissions = await db.Submissions
            .AsNoTracking()
            .AnyAsync(s => s.ContestId == contestId, ct);

        if (hasParticipants || hasSubmissions)
        {
            throw new ConflictException(
                "Không thể xóa kỳ thi đã có thí sinh tham gia hoặc bài nộp.",
                "CONTEST_HAS_PARTICIPANTS");
        }

        // Kiểm tra lại điều kiện không có thí sinh ngay trong lệnh DELETE để tránh race condition.
        var deleted = await db.Contests
            .Where(c =>
                c.Id == contestId &&
                !db.ContestParticipants.Any(p => p.ContestId == c.Id) &&
                !db.Submissions.Any(s => s.ContestId == c.Id))
            .ExecuteDeleteAsync(ct);

        if (deleted == 0)
        {
            throw new ConflictException(
                "Không thể xóa kỳ thi đã có thí sinh tham gia hoặc bài nộp.",
                "CONTEST_HAS_PARTICIPANTS");
        }

        await cache.DeleteAsync(RedisCacheKeys.PublishedContests);
        await cache.DeleteAsync(RedisCacheKeys.ContestStandings(contestId));
    }

    public async Task<IReadOnlyList<AdminContestParticipantDto>> GetAdminParticipantsAsync(
        Guid contestId,
        string? search = null,
        CancellationToken ct = default)
    {
        var contest = await db.Contests
            .AsNoTracking()
            .Where(c => c.Id == contestId)
            .Select(c => new
            {
                c.Id,
                c.StartAt,
                c.EndAt,
                c.PenaltyMinutes,
                Problems = c.Problems
                    .Select(p => new { p.ProblemId, p.Points })
                    .ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (contest is null)
        {
            throw new NotFoundException("Không tìm thấy kỳ thi.", "CONTEST_NOT_FOUND");
        }

        var participants = await db.ContestParticipants
            .AsNoTracking()
            .Where(p => p.ContestId == contestId)
            .OrderBy(p => p.RegisteredAt)
            .ToListAsync(ct);

        if (participants.Count == 0)
        {
            return [];
        }

        var userIds = participants.Select(p => p.UserId).Distinct().ToList();
        var userSummaries = await db.GetUserSummariesAsync(userIds, ct);

        var submissions = await db.Submissions
            .AsNoTracking()
            .Where(s => s.ContestId == contestId && userIds.Contains(s.UserId))
            .OrderBy(s => s.SubmittedAt)
            .Select(s => new
            {
                s.UserId,
                s.ProblemId,
                s.Status,
                s.SubmittedAt
            })
            .ToListAsync(ct);

        var subsByUser = submissions
            .GroupBy(s => s.UserId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var searchTerm = search?.Trim();
        var rows = new List<AdminContestParticipantDto>(participants.Count);

        foreach (var participant in participants)
        {
            userSummaries.TryGetValue(participant.UserId, out var summary);
            var fullName = summary?.FullName ?? "Học viên";
            var email = summary?.Email ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(searchTerm) &&
                !fullName.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) &&
                !email.Contains(searchTerm, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var userSubs = subsByUser.GetValueOrDefault(participant.UserId);
            var submissionCount = userSubs?.Count ?? 0;
            var lastSubmittedAt = submissionCount > 0 ? userSubs![^1].SubmittedAt : (DateTimeOffset?)null;

            var solvedCount = 0;
            var totalPoints = 0;
            var totalPenalty = 0;

            if (userSubs is not null && userSubs.Count > 0)
            {
                foreach (var prob in contest.Problems)
                {
                    var pSubs = userSubs
                        .Where(s =>
                            s.ProblemId == prob.ProblemId &&
                            s.SubmittedAt >= contest.StartAt &&
                            s.SubmittedAt <= contest.EndAt)
                        .ToList();

                    var firstAc = pSubs.FirstOrDefault(s => s.Status == "Accepted");
                    if (firstAc is null)
                    {
                        continue;
                    }

                    var acMinutes = Math.Max(0, (int)Math.Floor((firstAc.SubmittedAt - contest.StartAt).TotalMinutes));
                    var wrongBeforeAc = pSubs.Count(s =>
                        s.SubmittedAt < firstAc.SubmittedAt &&
                        !NonPenalizedStatuses.Contains(s.Status));

                    solvedCount++;
                    totalPoints += prob.Points;
                    totalPenalty += acMinutes + wrongBeforeAc * contest.PenaltyMinutes;
                }
            }

            rows.Add(new AdminContestParticipantDto(
                participant.UserId,
                fullName,
                email,
                participant.RegisteredAt,
                solvedCount,
                contest.Problems.Count,
                totalPoints,
                totalPenalty,
                submissionCount,
                lastSubmittedAt));
        }

        return rows
            .OrderByDescending(r => r.SolvedCount)
            .ThenBy(r => r.TotalPenalty)
            .ThenByDescending(r => r.SubmissionCount)
            .ThenBy(r => r.RegisteredAt)
            .ToList();
    }

    public async Task RemoveAdminParticipantAsync(Guid contestId, Guid userId, CancellationToken ct = default)
    {
        var contestExists = await db.Contests
            .AsNoTracking()
            .AnyAsync(c => c.Id == contestId, ct);

        if (!contestExists)
        {
            throw new NotFoundException("Không tìm thấy kỳ thi.", "CONTEST_NOT_FOUND");
        }

        var hasSubmissions = await db.Submissions
            .AsNoTracking()
            .AnyAsync(s => s.ContestId == contestId && s.UserId == userId, ct);

        if (hasSubmissions)
        {
            throw new ConflictException(
                "Không thể gỡ thí sinh đã nộp bài trong kỳ thi này.",
                "CONTEST_PARTICIPANT_HAS_SUBMISSIONS");
        }

        var deleted = await db.ContestParticipants
            .Where(p =>
                p.ContestId == contestId &&
                p.UserId == userId &&
                !db.Submissions.Any(s => s.ContestId == contestId && s.UserId == userId))
            .ExecuteDeleteAsync(ct);

        if (deleted == 0)
        {
            var stillHasSub = await db.Submissions
                .AsNoTracking()
                .AnyAsync(s => s.ContestId == contestId && s.UserId == userId, ct);

            if (stillHasSub)
            {
                throw new ConflictException(
                    "Không thể gỡ thí sinh đã nộp bài trong kỳ thi này.",
                    "CONTEST_PARTICIPANT_HAS_SUBMISSIONS");
            }

            throw new NotFoundException("Không tìm thấy thí sinh trong kỳ thi.", "CONTEST_PARTICIPANT_NOT_FOUND");
        }

        await cache.DeleteAsync(RedisCacheKeys.PublishedContests);
        await cache.DeleteAsync(RedisCacheKeys.ContestStandings(contestId));
    }

    private async Task<(
        string Title,
        string? Description,
        int PenaltyMinutes,
        List<UpsertContestProblemInput> OrderedProblems)> ValidateRequestAsync(
        UpsertContestRequest request,
        CancellationToken ct)
    {
        var title = (request.Title ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(title) || title.Length > 200)
        {
            throw new AppException("Tên kỳ thi không được để trống và tối đa 200 ký tự.", 400, "VALIDATION_ERROR");
        }

        var description = string.IsNullOrWhiteSpace(request.Description)
            ? null
            : request.Description.Trim();
        if (description is { Length: > 2000 })
        {
            throw new AppException("Mô tả kỳ thi tối đa 2000 ký tự.", 400, "VALIDATION_ERROR");
        }

        if (request.EndAt <= request.StartAt)
        {
            throw new AppException("Thời gian kết thúc phải sau thời gian bắt đầu.", 400, "INVALID_TIME_RANGE");
        }

        var penaltyMinutes = Math.Clamp(request.PenaltyMinutes, 0, 120);

        var rawProblems = request.Problems ?? [];
        var ordered = new List<UpsertContestProblemInput>(rawProblems.Count);
        var seen = new HashSet<Guid>();
        foreach (var item in rawProblems)
        {
            if (item.ProblemId == Guid.Empty) continue;
            if (seen.Add(item.ProblemId))
            {
                ordered.Add(new UpsertContestProblemInput(item.ProblemId, Math.Clamp(item.Points, 10, 1000)));
            }
        }

        if (ordered.Count == 0)
        {
            throw new AppException("Mỗi kỳ thi phải có ít nhất 1 bài tập.", 400, "MIN_CONTEST_PROBLEMS");
        }

        var ids = ordered.Select(x => x.ProblemId).ToList();
        var contestProblems = await db.Problems
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Scope })
            .ToListAsync(ct);

        if (contestProblems.Count != ids.Count)
        {
            throw new NotFoundException("Một hoặc nhiều bài tập được chọn không tồn tại.", "PROBLEM_NOT_FOUND");
        }

        if (contestProblems.Any(p => !string.Equals(p.Scope, "Contest", StringComparison.OrdinalIgnoreCase)))
        {
            throw new AppException(
                "Chỉ được gắn bài tập thuộc phạm vi Kỳ thi (Contest) vào đề thi. Vui lòng tạo mới hoặc nhân bản từ kho Luyện tập.",
                400,
                "INVALID_CONTEST_PROBLEM_SCOPE");
        }

        return (title, description, penaltyMinutes, ordered);
    }

    private sealed record CachedContestProblemRow(
        Guid ProblemId,
        string Label,
        int OrderIndex,
        int Points,
        string ProblemCode,
        string ProblemTitle,
        string Difficulty);

    private sealed record CachedContestRow(
        Guid Id,
        string Code,
        string Title,
        string? Description,
        DateTimeOffset StartAt,
        DateTimeOffset EndAt,
        int PenaltyMinutes,
        bool IsPublished,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        int ParticipantCount,
        List<CachedContestProblemRow> Problems,
        bool RequireProctoring = false,
        int MaxViolations = 3);

    private async Task<IReadOnlyList<ContestSummaryDto>> LoadContestsAsync(
        bool publishedOnly,
        Guid? currentUserId,
        CancellationToken ct,
        Guid? singleContestId = null)
    {
        var now = DateTimeOffset.UtcNow;
        List<CachedContestRow>? rows = null;
        var canUsePublishedCache = publishedOnly && !singleContestId.HasValue;

        if (canUsePublishedCache)
        {
            var cachedJson = await cache.GetAsync(RedisCacheKeys.PublishedContests);
            if (!string.IsNullOrEmpty(cachedJson))
            {
                rows = JsonSerializer.Deserialize<List<CachedContestRow>>(cachedJson);
            }
        }

        if (rows is null)
        {
            var query = db.Contests.AsNoTracking().AsQueryable();

            if (singleContestId.HasValue)
            {
                query = query.Where(c => c.Id == singleContestId.Value);
            }
            if (publishedOnly)
            {
                query = query.Where(c => c.IsPublished);
            }

            rows = await query
                .OrderByDescending(c => c.StartAt)
                .Select(c => new CachedContestRow(
                    c.Id,
                    c.Code,
                    c.Title,
                    c.Description,
                    c.StartAt,
                    c.EndAt,
                    c.PenaltyMinutes,
                    c.IsPublished,
                    c.CreatedAt,
                    c.UpdatedAt,
                    c.Participants.Count,
                    c.Problems
                        .OrderBy(cp => cp.OrderIndex)
                        .Select(cp => new CachedContestProblemRow(
                            cp.ProblemId,
                            cp.Label,
                            cp.OrderIndex,
                            cp.Points,
                            cp.Problem.Code,
                            cp.Problem.Title,
                            cp.Problem.Difficulty))
                        .ToList(),
                    c.RequireProctoring,
                    c.MaxViolations))
                .ToListAsync(ct);

            if (canUsePublishedCache)
            {
                await cache.SetAsync(RedisCacheKeys.PublishedContests, JsonSerializer.Serialize(rows), PublishedContestsCacheTtl);
            }
        }

        var registeredContestIds = new HashSet<Guid>();
        var mySubsByContestAndProblem = new Dictionary<(Guid ContestId, Guid ProblemId), (string Status, int Wrong, int? AcMinutes)>();

        if (currentUserId.HasValue && rows.Count > 0)
        {
            var contestIds = rows.Select(r => r.Id).ToList();
            registeredContestIds = (await db.ContestParticipants
                .AsNoTracking()
                .Where(p => p.UserId == currentUserId.Value && contestIds.Contains(p.ContestId))
                .Select(p => p.ContestId)
                .ToListAsync(ct))
                .ToHashSet();

            var windowMap = rows.ToDictionary(r => r.Id, r => (r.StartAt, r.EndAt));
            var mySubs = await db.Submissions
                .AsNoTracking()
                .Where(s =>
                    s.UserId == currentUserId.Value &&
                    s.ContestId != null &&
                    contestIds.Contains(s.ContestId.Value))
                .OrderBy(s => s.SubmittedAt)
                .Select(s => new { ContestId = s.ContestId!.Value, s.ProblemId, s.Status, s.SubmittedAt })
                .ToListAsync(ct);

            foreach (var grp in mySubs.GroupBy(s => (s.ContestId, s.ProblemId)))
            {
                var (startAt, endAt) = windowMap[grp.Key.ContestId];
                var list = grp.Where(s => s.SubmittedAt >= startAt && s.SubmittedAt <= endAt).ToList();
                if (list.Count == 0)
                {
                    continue;
                }

                var firstAc = list.FirstOrDefault(s => s.Status == "Accepted");
                if (firstAc is not null)
                {
                    var acMinutes = Math.Max(0, (int)Math.Floor((firstAc.SubmittedAt - startAt).TotalMinutes));
                    var wrongBeforeAc = list.Count(s =>
                        s.SubmittedAt < firstAc.SubmittedAt &&
                        !NonPenalizedStatuses.Contains(s.Status));
                    mySubsByContestAndProblem[grp.Key] = ("Accepted", wrongBeforeAc, acMinutes);
                }
                else
                {
                    var wrong = list.Count(s => !NonPenalizedStatuses.Contains(s.Status));
                    mySubsByContestAndProblem[grp.Key] = ("Attempted", wrong, null);
                }
            }
        }

        return rows.Select(r =>
        {
            var hideProblems = publishedOnly && now < r.StartAt;
            var problemDtos = hideProblems
                ? new List<ContestProblemItemDto>()
                : r.Problems.Select(p =>
                {
                    var found = mySubsByContestAndProblem.TryGetValue((r.Id, p.ProblemId), out var stat);
                    return new ContestProblemItemDto(
                        p.ProblemId,
                        p.Label,
                        p.OrderIndex,
                        p.Points,
                        p.ProblemCode,
                        p.ProblemTitle,
                        p.Difficulty,
                        found ? stat.Status : "Untouched",
                        found ? stat.Wrong : 0,
                        found ? stat.AcMinutes : null);
                }).ToList();

            return new ContestSummaryDto(
                r.Id,
                r.Code,
                r.Title,
                r.Description,
                r.StartAt,
                r.EndAt,
                r.PenaltyMinutes,
                r.IsPublished,
                ComputeStatus(r.StartAt, r.EndAt, now),
                r.Problems.Count,
                r.ParticipantCount,
                registeredContestIds.Contains(r.Id),
                r.CreatedAt,
                r.UpdatedAt,
                problemDtos,
                r.RequireProctoring,
                r.MaxViolations);
        }).ToList();
    }

    private async Task<string> GenerateContestCodeAsync(CancellationToken ct)
    {
        var existingCodes = await db.Contests
            .AsNoTracking()
            .Where(c => c.Code.StartsWith("CT-"))
            .Select(c => c.Code)
            .ToListAsync(ct);

        var maxNum = 0;
        foreach (var code in existingCodes)
        {
            if (code.Length > 3 && int.TryParse(code[3..], out var num) && num > maxNum)
            {
                maxNum = num;
            }
        }

        return $"CT-{maxNum + 1:D3}";
    }

    private static string ComputeStatus(DateTimeOffset startAt, DateTimeOffset endAt, DateTimeOffset now)
    {
        if (now < startAt) return "Upcoming";
        if (now <= endAt) return "Running";
        return "Ended";
    }

    internal sealed record RawStandingRow(
        Guid UserId,
        string FullName,
        int SolvedCount,
        int TotalPenalty,
        int LastAcMinutes,
        List<ContestStandingProblemCellDto> Cells);

    internal static IReadOnlyList<ContestStandingRowDto> RankStandings(
        IEnumerable<RawStandingRow> rawRows,
        Guid? currentUserId)
    {
        var sorted = rawRows
            .OrderByDescending(r => r.SolvedCount)
            .ThenBy(r => r.TotalPenalty)
            .ThenBy(r => r.LastAcMinutes)
            .ThenBy(r => r.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var ranked = new List<ContestStandingRowDto>(sorted.Count);
        var currentRank = 0;
        RawStandingRow? previous = null;

        for (var i = 0; i < sorted.Count; i++)
        {
            var row = sorted[i];
            if (previous is null ||
                row.SolvedCount != previous.SolvedCount ||
                row.TotalPenalty != previous.TotalPenalty ||
                row.LastAcMinutes != previous.LastAcMinutes)
            {
                currentRank = i + 1;
            }

            ranked.Add(new ContestStandingRowDto(
                currentRank,
                row.UserId,
                row.FullName,
                row.SolvedCount,
                row.TotalPenalty,
                currentUserId.HasValue && row.UserId == currentUserId.Value,
                row.Cells));

            previous = row;
        }

        return ranked;
    }

    private static readonly HashSet<string> ValidViolationTypes = new(StringComparer.Ordinal)
    {
        "ExitFullscreen",
        "TabSwitch",
        "WindowBlur"
    };

    public async Task<ContestProctoringStatusDto> GetProctoringStatusAsync(
        Guid contestId,
        Guid userId,
        CancellationToken ct = default)
    {
        var contest = await db.Contests
            .AsNoTracking()
            .Where(c => c.Id == contestId && c.IsPublished)
            .Select(c => new { c.Id, c.RequireProctoring, c.MaxViolations })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy kỳ thi.", "CONTEST_NOT_FOUND");

        var participant = await db.ContestParticipants
            .AsNoTracking()
            .Where(p => p.ContestId == contestId && p.UserId == userId)
            .Select(p => new { p.ViolationCount, p.IsLocked, p.LockReason })
            .FirstOrDefaultAsync(ct)
            ?? throw new ForbiddenException("Bạn chưa đăng ký tham gia kỳ thi này.", "CONTEST_NOT_REGISTERED");

        return new ContestProctoringStatusDto(
            contest.RequireProctoring,
            contest.MaxViolations,
            participant.ViolationCount,
            participant.IsLocked,
            participant.LockReason);
    }

    public async Task<ContestProctoringStatusDto> ReportViolationAsync(
        Guid contestId,
        Guid userId,
        ReportContestViolationRequest request,
        CancellationToken ct = default)
    {
        var violationType = request.ViolationType?.Trim() ?? string.Empty;
        if (!ValidViolationTypes.Contains(violationType))
        {
            throw new AppException("Loại vi phạm không hợp lệ.", 400, "VALIDATION_ERROR");
        }

        var contest = await db.Contests
            .AsNoTracking()
            .Where(c => c.Id == contestId && c.IsPublished)
            .Select(c => new { c.Id, c.StartAt, c.EndAt, c.RequireProctoring, c.MaxViolations })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy kỳ thi.", "CONTEST_NOT_FOUND");

        var participant = await db.ContestParticipants
            .FirstOrDefaultAsync(p => p.ContestId == contestId && p.UserId == userId, ct)
            ?? throw new ForbiddenException("Bạn chưa đăng ký tham gia kỳ thi này.", "CONTEST_NOT_REGISTERED");

        var now = DateTimeOffset.UtcNow;
        if (!contest.RequireProctoring || now < contest.StartAt || now > contest.EndAt || participant.IsLocked)
        {
            return new ContestProctoringStatusDto(
                contest.RequireProctoring,
                contest.MaxViolations,
                participant.ViolationCount,
                participant.IsLocked,
                participant.LockReason);
        }

        var details = string.IsNullOrWhiteSpace(request.Details)
            ? null
            : request.Details.Trim()[..Math.Min(500, request.Details.Trim().Length)];

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        db.ContestViolationLogs.Add(new ContestViolationLog
        {
            Id = Guid.NewGuid(),
            ContestId = contestId,
            UserId = userId,
            ViolationType = violationType,
            Details = details,
            CreatedAt = now
        });

        participant.ViolationCount += 1;
        if (participant.ViolationCount >= contest.MaxViolations)
        {
            participant.IsLocked = true;
            participant.LockedAt = now;
            participant.LockReason = $"Vượt quá giới hạn vi phạm quy chế kỳ thi ({participant.ViolationCount}/{contest.MaxViolations}).";
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new ContestProctoringStatusDto(
            contest.RequireProctoring,
            contest.MaxViolations,
            participant.ViolationCount,
            participant.IsLocked,
            participant.LockReason);
    }

    public async Task<AdminContestProctoringDto> GetAdminProctoringAsync(
        Guid contestId,
        CancellationToken ct = default)
    {
        var contest = await db.Contests
            .AsNoTracking()
            .Where(c => c.Id == contestId)
            .Select(c => new { c.Id, c.RequireProctoring, c.MaxViolations })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy kỳ thi.", "CONTEST_NOT_FOUND");

        var rawParticipants = await db.ContestParticipants
            .AsNoTracking()
            .Where(p => p.ContestId == contestId)
            .Select(p => new
            {
                p.UserId,
                p.ViolationCount,
                p.IsLocked,
                p.LockedAt,
                p.LockReason
            })
            .ToListAsync(ct);

        var userIds = rawParticipants.Select(p => p.UserId).Distinct().ToList();
        var userMap = await db.GetUserSummariesAsync(userIds, ct);

        var rawLogs = await db.ContestViolationLogs
            .AsNoTracking()
            .Where(l => l.ContestId == contestId)
            .OrderByDescending(l => l.CreatedAt)
            .Select(l => new { l.UserId, l.ViolationType, l.CreatedAt })
            .ToListAsync(ct);

        var lastLogByUser = rawLogs
            .GroupBy(l => l.UserId)
            .ToDictionary(g => g.Key, g => g.First());

        var participants = rawParticipants
            .Select(p =>
            {
                var user = userMap.GetValueOrDefault(p.UserId);
                var hasLast = lastLogByUser.TryGetValue(p.UserId, out var lastLog);
                return new AdminContestProctoringParticipantDto(
                    p.UserId,
                    user?.FullName ?? "Thí sinh",
                    user?.Email ?? string.Empty,
                    p.ViolationCount,
                    p.IsLocked,
                    p.LockedAt,
                    p.LockReason,
                    hasLast ? lastLog!.ViolationType : null,
                    hasLast ? lastLog!.CreatedAt : null);
            })
            .OrderByDescending(p => p.IsLocked)
            .ThenByDescending(p => p.ViolationCount)
            .ThenBy(p => p.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new AdminContestProctoringDto(
            contest.Id,
            contest.RequireProctoring,
            contest.MaxViolations,
            participants.Count,
            participants.Sum(p => p.ViolationCount),
            participants.Count(p => p.ViolationCount > 0 && !p.IsLocked),
            participants.Count(p => p.IsLocked),
            participants);
    }

    public async Task<IReadOnlyList<AdminContestViolationLogDto>> GetAdminParticipantViolationsAsync(
        Guid contestId,
        Guid userId,
        CancellationToken ct = default)
    {
        var exists = await db.ContestParticipants
            .AsNoTracking()
            .AnyAsync(p => p.ContestId == contestId && p.UserId == userId, ct);
        if (!exists)
        {
            throw new NotFoundException("Không tìm thấy thí sinh trong kỳ thi.", "PARTICIPANT_NOT_FOUND");
        }

        return await db.ContestViolationLogs
            .AsNoTracking()
            .Where(l => l.ContestId == contestId && l.UserId == userId)
            .OrderByDescending(l => l.CreatedAt)
            .Select(l => new AdminContestViolationLogDto(l.Id, l.ViolationType, l.Details, l.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task UnlockParticipantAsync(
        Guid contestId,
        Guid userId,
        Guid adminUserId,
        bool resetViolationCount,
        CancellationToken ct = default)
    {
        var participant = await db.ContestParticipants
            .FirstOrDefaultAsync(p => p.ContestId == contestId && p.UserId == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy thí sinh trong kỳ thi.", "PARTICIPANT_NOT_FOUND");

        participant.IsLocked = false;
        participant.LockedAt = null;
        participant.LockReason = null;
        participant.UnlockedBy = adminUserId;
        participant.UnlockedAt = DateTimeOffset.UtcNow;
        if (resetViolationCount)
        {
            participant.ViolationCount = 0;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task LockParticipantAsync(
        Guid contestId,
        Guid userId,
        string? reason,
        CancellationToken ct = default)
    {
        var participant = await db.ContestParticipants
            .FirstOrDefaultAsync(p => p.ContestId == contestId && p.UserId == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy thí sinh trong kỳ thi.", "PARTICIPANT_NOT_FOUND");

        participant.IsLocked = true;
        participant.LockedAt = DateTimeOffset.UtcNow;
        participant.LockReason = string.IsNullOrWhiteSpace(reason)
            ? "Bị khóa bởi quản trị viên kỳ thi."
            : reason.Trim()[..Math.Min(500, reason.Trim().Length)];

        await db.SaveChangesAsync(ct);
    }

    private static string IndexToLabel(int index)
    {
        if (index < 26)
        {
            return ((char)('A' + index)).ToString();
        }
        return $"P{index + 1}";
    }
}
