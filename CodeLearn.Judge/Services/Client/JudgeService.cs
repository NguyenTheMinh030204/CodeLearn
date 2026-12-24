using System.Security.Cryptography;
using System.Text.Json;
using CodeLearn.Judge.Data;
using CodeLearn.Judge.DTOs.Client;
using CodeLearn.Judge.Entities;
using CodeLearn.Judge.Services.Judge;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CodeLearn.Judge.Services.Client;

public sealed class JudgeService(
    IJudgeDbContext db,
    IJudge0Client judge0Client,
    IJudgeSubmissionQueue submissionQueue,
    IRedisCacheService cache) : IJudgeService
{
    private const int MaxSourceCodeLength = 64 * 1024;
    private const int MaxCustomInputLength = 64 * 1024;
    private static readonly TimeSpan ActiveLanguagesCacheTtl = TimeSpan.FromHours(2);
    private static readonly TimeSpan SubmitLockTtl = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SubmitIdempotencyTtl = TimeSpan.FromMinutes(10);

    public async Task<IReadOnlyList<ProgrammingLanguageDto>> GetActiveLanguagesAsync(CancellationToken ct = default)
    {
        var cachedJson = await cache.GetAsync(RedisCacheKeys.ActiveLanguages);
        if (!string.IsNullOrEmpty(cachedJson))
        {
            var cached = JsonSerializer.Deserialize<List<ProgrammingLanguageDto>>(cachedJson);
            if (cached is not null)
            {
                return cached;
            }
        }

        var items = await db.ProgrammingLanguages
            .AsNoTracking()
            .Where(l => l.IsActive)
            .OrderBy(l => l.Name)
            .Select(l => new ProgrammingLanguageDto(
                l.Id,
                l.Code,
                l.Name,
                l.Judge0LanguageId,
                l.MonacoLanguage,
                l.DefaultTemplate,
                l.IsActive))
            .ToListAsync(ct);

        await cache.SetAsync(RedisCacheKeys.ActiveLanguages, JsonSerializer.Serialize(items), ActiveLanguagesCacheTtl);
        return items;
    }

    public async Task<PaginatedResult<ProblemListItemDto>> GetProblemsAsync(
        ProblemFilterQuery query,
        Guid? currentUserId,
        CancellationToken ct = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var problemsQuery = db.Problems
            .AsNoTracking()
            .Where(p => p.IsPublished && p.Scope == "Practice");

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            problemsQuery = problemsQuery.Where(p =>
                p.Title.ToLower().Contains(term) ||
                p.Code.ToLower().Contains(term));
        }

        if (query.CategoryId.HasValue)
        {
            problemsQuery = problemsQuery.Where(p => p.CategoryId == query.CategoryId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Difficulty))
        {
            var diff = query.Difficulty.Trim();
            problemsQuery = problemsQuery.Where(p => p.Difficulty == diff);
        }

        var solvedProblemIds = currentUserId.HasValue
            ? (await db.UserSolvedProblems
                .AsNoTracking()
                .Where(sp => sp.UserId == currentUserId.Value)
                .Select(sp => sp.ProblemId)
                .ToListAsync(ct))
                .ToHashSet()
            : [];

        if (string.Equals(query.Status, "solved", StringComparison.OrdinalIgnoreCase))
        {
            problemsQuery = problemsQuery.Where(p => solvedProblemIds.Contains(p.Id));
        }
        else if (string.Equals(query.Status, "unsolved", StringComparison.OrdinalIgnoreCase))
        {
            problemsQuery = problemsQuery.Where(p => !solvedProblemIds.Contains(p.Id));
        }

        var total = await problemsQuery.CountAsync(ct);
        var problems = await problemsQuery
            .OrderBy(p => p.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var problemIds = problems.Select(p => p.Id).ToList();
        var categoryIds = problems.Select(p => p.CategoryId).Distinct().ToList();
        var categoryNames = await db.GetCategoryNamesAsync(categoryIds, ct);

        var langCounts = await db.ProblemLanguages
            .AsNoTracking()
            .Where(pl => problemIds.Contains(pl.ProblemId))
            .GroupBy(pl => pl.ProblemId)
            .Select(g => new { ProblemId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ProblemId, x => x.Count, ct);

        var attemptCounts = currentUserId.HasValue && problemIds.Count > 0
            ? await db.Submissions
                .AsNoTracking()
                .Where(s => s.UserId == currentUserId.Value && problemIds.Contains(s.ProblemId))
                .GroupBy(s => s.ProblemId)
                .Select(g => new { ProblemId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.ProblemId, x => x.Count, ct)
            : new Dictionary<Guid, int>();

        var startedAttemptProblemIds = currentUserId.HasValue && problemIds.Count > 0
            ? (await db.ProblemAttempts
                .AsNoTracking()
                .Where(a => a.UserId == currentUserId.Value && problemIds.Contains(a.ProblemId))
                .Select(a => a.ProblemId)
                .ToListAsync(ct))
                .ToHashSet()
            : [];

        var items = problems.Select(p => new ProblemListItemDto(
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
            categoryNames.GetValueOrDefault(p.CategoryId, "Khác"),
            solvedProblemIds.Contains(p.Id),
            attemptCounts.GetValueOrDefault(p.Id, 0),
            langCounts.GetValueOrDefault(p.Id, 0),
            startedAttemptProblemIds.Contains(p.Id),
            p.Scope)).ToList();

        return PaginatedResult<ProblemListItemDto>.Create(items, total, page, pageSize);
    }

    public async Task<ProblemDetailDto> GetProblemDetailAsync(
        string idOrSlug,
        Guid? currentUserId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(idOrSlug))
        {
            throw new AppException("Thiếu mã hoặc slug bài tập.", 400, "BAD_REQUEST");
        }

        var trimmed = idOrSlug.Trim();
        Problem? problem;
        if (Guid.TryParse(trimmed, out var problemId))
        {
            problem = await db.Problems.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == problemId && p.IsPublished, ct);
        }
        else
        {
            var lowered = trimmed.ToLowerInvariant();
            problem = await db.Problems.AsNoTracking()
                .FirstOrDefaultAsync(p => (p.Slug == lowered || p.Code.ToLower() == lowered) && p.IsPublished, ct);
        }

        if (problem is null)
        {
            throw new NotFoundException("Không tìm thấy bài tập lập trình.", "PROBLEM_NOT_FOUND");
        }

        await EnsureProblemAccessAsync(currentUserId, problem.Id, ct);

        var categoryName = await db.GetCategoryNameAsync(problem.CategoryId, ct) ?? "Khác";

        var allowedLanguages = await db.ProblemLanguages
            .AsNoTracking()
            .Where(pl => pl.ProblemId == problem.Id && pl.Language.IsActive)
            .OrderBy(pl => pl.Language.Name)
            .Select(pl => new AllowedLanguageDto(
                pl.Language.Id,
                pl.Language.Code,
                pl.Language.Name,
                pl.Language.Judge0LanguageId,
                pl.Language.MonacoLanguage,
                pl.Language.DefaultTemplate,
                pl.Language.IsActive,
                pl.StarterCode ?? pl.Language.DefaultTemplate))
            .ToListAsync(ct);

        // BR-18: Chỉ trả về Sample Test Case cho Client.
        var sampleTestCases = await db.TestCases
            .AsNoTracking()
            .Where(tc => tc.ProblemId == problem.Id && tc.IsSample)
            .OrderBy(tc => tc.OrderIndex)
            .Select(tc => new PublicTestCaseDto(
                tc.Id,
                tc.ProblemId,
                tc.Input,
                tc.ExpectedOutput,
                true,
                tc.Explanation,
                tc.OrderIndex))
            .ToListAsync(ct);

        var isSolved = currentUserId.HasValue && await db.UserSolvedProblems
            .AsNoTracking()
            .AnyAsync(sp => sp.UserId == currentUserId.Value && sp.ProblemId == problem.Id, ct);

        DateTimeOffset? attemptStartedAt = null;
        DateTimeOffset? attemptDeadlineAt = null;
        var isOvertime = false;

        if (currentUserId.HasValue && problem.Scope == "Practice" && problem.AttemptDurationMinutes is > 0 && !isSolved)
        {
            var attempt = await db.ProblemAttempts
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.UserId == currentUserId.Value && a.ProblemId == problem.Id, ct);
            if (attempt is not null)
            {
                attemptStartedAt = attempt.StartedAt;
                attemptDeadlineAt = attempt.DeadlineAt;
                isOvertime = DateTimeOffset.UtcNow > attempt.DeadlineAt;
            }
        }

        return new ProblemDetailDto(
            new ProblemDto(
                problem.Id,
                problem.CategoryId,
                problem.LessonId,
                problem.Code,
                problem.Title,
                problem.Slug,
                problem.DescriptionMarkdown,
                problem.Difficulty,
                problem.TimeLimitMs,
                problem.MemoryLimitKb,
                problem.ProblemType,
                problem.SqlInitScript,
                problem.AttemptDurationMinutes,
                problem.IsPublished,
                problem.CreatedBy,
                problem.CreatedAt,
                problem.UpdatedAt,
                problem.Scope),
            categoryName,
            allowedLanguages,
            sampleTestCases,
            isSolved,
            attemptStartedAt,
            attemptDeadlineAt,
            isOvertime);
    }

    public async Task<ProblemAttemptDto> StartProblemAttemptAsync(
        Guid userId,
        Guid problemId,
        CancellationToken ct = default)
    {
        var problem = await db.Problems
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == problemId && p.IsPublished, ct)
            ?? throw new NotFoundException("Không tìm thấy bài tập lập trình.", "PROBLEM_NOT_FOUND");

        if (problem.Scope != "Practice" || problem.AttemptDurationMinutes is not > 0)
        {
            throw new AppException("Bài tập này không áp dụng giới hạn thời gian.", 400, "ATTEMPT_TIMER_NOT_ENABLED");
        }

        var existing = await db.ProblemAttempts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.UserId == userId && a.ProblemId == problemId, ct);

        if (existing is not null)
        {
            return new ProblemAttemptDto(
                existing.ProblemId,
                existing.StartedAt,
                existing.DeadlineAt,
                DateTimeOffset.UtcNow > existing.DeadlineAt);
        }

        var now = DateTimeOffset.UtcNow;
        var deadline = now.AddMinutes(problem.AttemptDurationMinutes.Value);
        var attempt = new ProblemAttempt
        {
            UserId = userId,
            ProblemId = problemId,
            StartedAt = now,
            DeadlineAt = deadline
        };

        db.ProblemAttempts.Add(attempt);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            var concurrent = await db.ProblemAttempts
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.UserId == userId && a.ProblemId == problemId, ct);
            if (concurrent is not null)
            {
                return new ProblemAttemptDto(
                    concurrent.ProblemId,
                    concurrent.StartedAt,
                    concurrent.DeadlineAt,
                    DateTimeOffset.UtcNow > concurrent.DeadlineAt);
            }
            throw;
        }

        return new ProblemAttemptDto(attempt.ProblemId, attempt.StartedAt, attempt.DeadlineAt, false);
    }

    public async Task<RunCodeResultDto> RunCodeAsync(
        Guid userId,
        RunCodeRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.SourceCode))
        {
            throw new AppException("Mã nguồn không được để trống.", 400, "VALIDATION_ERROR");
        }

        if (request.SourceCode.Length > MaxSourceCodeLength)
        {
            throw new AppException("Mã nguồn vượt quá giới hạn tối đa 64 KB.", 400, "PAYLOAD_TOO_LARGE");
        }

        if (request.CustomInput is not null && request.CustomInput.Length > MaxCustomInputLength)
        {
            throw new AppException("Dữ liệu đầu vào tùy chỉnh vượt quá giới hạn tối đa 64 KB.", 400, "PAYLOAD_TOO_LARGE");
        }

        var (problem, language) = await ValidateProblemAndLanguageAsync(userId, request.ProblemId, request.LanguageId, ct);
        await EnsureAttemptStartedIfRequiredAsync(userId, problem, ct);

        // Chạy thử với custom input chỉ thực thi một lần và không lưu vào CSDL (BR-07).
        if (!string.IsNullOrWhiteSpace(request.CustomInput))
        {
            var (source, stdin) = JudgeQueueService.PrepareSourceAndStdin(problem, request.SourceCode, request.CustomInput);
            var exec = await judge0Client.ExecuteAsync(
                new Judge0ExecutionRequest(
                    language.Judge0LanguageId,
                    source,
                    stdin,
                    null,
                    problem.TimeLimitMs,
                    problem.MemoryLimitKb),
                ct);

            return new RunCodeResultDto(
                exec.Status,
                exec.Stdout,
                exec.CompileOutput ?? exec.Stderr ?? exec.Message,
                exec.ExecutionTimeMs,
                exec.MemoryUsedKb,
                []);
        }

        var samples = await db.TestCases
            .AsNoTracking()
            .Where(tc => tc.ProblemId == problem.Id && tc.IsSample)
            .OrderBy(tc => tc.OrderIndex)
            .ToListAsync(ct);

        if (samples.Count == 0)
        {
            var (source, stdin) = JudgeQueueService.PrepareSourceAndStdin(problem, request.SourceCode, string.Empty);
            var exec = await judge0Client.ExecuteAsync(
                new Judge0ExecutionRequest(
                    language.Judge0LanguageId,
                    source,
                    stdin,
                    null,
                    problem.TimeLimitMs,
                    problem.MemoryLimitKb),
                ct);

            return new RunCodeResultDto(
                exec.Status,
                exec.Stdout,
                exec.CompileOutput ?? exec.Stderr ?? exec.Message,
                exec.ExecutionTimeMs,
                exec.MemoryUsedKb,
                []);
        }

        var sampleResults = new List<RunSampleResultDto>(samples.Count);
        var overallStatus = "Accepted";
        string? firstStderr = null;
        var firstStdout = string.Empty;
        var maxTime = 0;
        var maxMem = 0;

        foreach (var tc in samples)
        {
            var (source, stdin) = JudgeQueueService.PrepareSourceAndStdin(problem, request.SourceCode, tc.Input);
            var exec = await judge0Client.ExecuteAsync(
                new Judge0ExecutionRequest(
                    language.Judge0LanguageId,
                    source,
                    stdin,
                    tc.ExpectedOutput,
                    problem.TimeLimitMs,
                    problem.MemoryLimitKb),
                ct);

            if (sampleResults.Count == 0)
            {
                firstStdout = exec.Stdout;
            }
            maxTime = Math.Max(maxTime, exec.ExecutionTimeMs);
            maxMem = Math.Max(maxMem, exec.MemoryUsedKb);

            var passed = exec.Status == "Accepted";
            if (!passed && overallStatus == "Accepted")
            {
                overallStatus = exec.Status;
            }
            firstStderr ??= exec.CompileOutput ?? exec.Stderr ?? exec.Message;

            sampleResults.Add(new RunSampleResultDto(
                tc.Id,
                tc.OrderIndex,
                passed,
                tc.Input,
                tc.ExpectedOutput,
                exec.Stdout));

            if (exec.Status == "Compilation Error")
            {
                break;
            }
        }

        return new RunCodeResultDto(
            overallStatus,
            firstStdout,
            firstStderr,
            maxTime,
            maxMem,
            sampleResults);
    }

    public async Task<SubmitCodeResponseDto> SubmitCodeAsync(
        Guid userId,
        SubmitCodeRequest request,
        string? idempotencyKey = null,
        CancellationToken ct = default)
    {
        var normalizedKey = string.IsNullOrWhiteSpace(idempotencyKey)
            ? null
            : idempotencyKey.Trim();
        if (normalizedKey is { Length: > 128 })
        {
            normalizedKey = normalizedKey[..128];
        }

        if (normalizedKey is not null)
        {
            var cachedRaw = await cache.GetAsync(RedisCacheKeys.SubmitIdempotency(userId, normalizedKey));
            if (!string.IsNullOrEmpty(cachedRaw))
            {
                var cachedResponse = JsonSerializer.Deserialize<SubmitCodeResponseDto>(cachedRaw);
                if (cachedResponse is not null)
                {
                    return cachedResponse;
                }
            }
        }

        if (string.IsNullOrWhiteSpace(request.SourceCode))
        {
            throw new AppException("Vui lòng nhập mã nguồn trước khi nộp bài.", 400, "VALIDATION_ERROR");
        }

        if (request.SourceCode.Length > MaxSourceCodeLength)
        {
            throw new AppException("Mã nguồn vượt quá giới hạn tối đa 64 KB.", 400, "PAYLOAD_TOO_LARGE");
        }

        var (problem, language) = await ValidateProblemAndLanguageAsync(userId, request.ProblemId, request.LanguageId, ct);

        // Chặn bấm đúp nút nộp bài liên tiếp trong 2 giây trước khi tạo bản ghi mới.
        var acquired = await cache.TryAcquireLockAsync(
            RedisCacheKeys.SubmitLock(userId, problem.Id),
            "1",
            SubmitLockTtl);
        if (!acquired)
        {
            throw new ConflictException(
                "Bạn vừa gửi yêu cầu nộp bài cho bài tập này, vui lòng đợi vài giây.",
                "DUPLICATE_SUBMIT_LOCK");
        }

        var now = DateTimeOffset.UtcNow;

        bool isOvertime;
        if (request.ContestId.HasValue)
        {
            var contest = await db.Contests
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == request.ContestId.Value && c.IsPublished, ct)
                ?? throw new NotFoundException("Không tìm thấy kỳ thi.", "CONTEST_NOT_FOUND");

            if (now < contest.StartAt)
            {
                throw new AppException("Kỳ thi chưa bắt đầu, chưa thể nộp bài.", 400, "CONTEST_NOT_STARTED");
            }

            if (now > contest.EndAt)
            {
                throw new AppException("Kỳ thi đã kết thúc, không thể nộp bài thêm.", 400, "CONTEST_ENDED");
            }

            var participant = await db.ContestParticipants
                .AsNoTracking()
                .Where(p => p.ContestId == contest.Id && p.UserId == userId)
                .Select(p => new { p.IsLocked, p.LockReason })
                .FirstOrDefaultAsync(ct);
            if (participant is null)
            {
                throw new ForbiddenException("Bạn cần đăng ký tham gia kỳ thi trước khi nộp bài.", "CONTEST_NOT_REGISTERED");
            }

            if (participant.IsLocked)
            {
                throw new ForbiddenException(
                    participant.LockReason ?? "Bài thi của bạn đã bị khóa do vi phạm quy chế kỳ thi.",
                    "CONTEST_PARTICIPANT_LOCKED");
            }

            var inContest = await db.ContestProblems
                .AsNoTracking()
                .AnyAsync(cp => cp.ContestId == contest.Id && cp.ProblemId == problem.Id, ct);
            if (!inContest)
            {
                throw new AppException("Bài tập này không thuộc kỳ thi hiện tại.", 400, "PROBLEM_NOT_IN_CONTEST");
            }

            isOvertime = false;
        }
        else
        {
            isOvertime = await CheckAttemptAndOvertimeAsync(userId, problem, ct);
        }

        var submission = new Submission
        {
            Code = GenerateSubmissionCode(now),
            UserId = userId,
            ProblemId = problem.Id,
            LanguageId = language.Id,
            ContestId = request.ContestId,
            SourceCode = request.SourceCode,
            Status = "Pending",
            IsOvertime = isOvertime,
            SubmittedAt = now
        };

        db.Submissions.Add(submission);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            submission.Code = GenerateSubmissionCode(now);
            await db.SaveChangesAsync(ct);
        }

        try
        {
            await submissionQueue.EnqueueAsync(submission.Id, ct);
        }
        catch
        {
            // Bài nộp đã lưu DB ở trạng thái Pending; watchdog sẽ tự động đẩy lại vào hàng đợi.
        }

        var response = new SubmitCodeResponseDto(
            submission.Id,
            submission.Code,
            submission.Status,
            submission.SubmittedAt);

        if (normalizedKey is not null)
        {
            await cache.SetAsync(
                RedisCacheKeys.SubmitIdempotency(userId, normalizedKey),
                JsonSerializer.Serialize(response),
                SubmitIdempotencyTtl);
        }

        return response;
    }

    public async Task<PaginatedResult<SubmissionListItemDto>> GetSubmissionsAsync(
        Guid userId,
        SubmissionFilterQuery query,
        CancellationToken ct = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var submissionsQuery = db.Submissions
            .AsNoTracking()
            .Where(s => s.UserId == userId);

        if (query.ProblemId.HasValue)
        {
            submissionsQuery = submissionsQuery.Where(s => s.ProblemId == query.ProblemId.Value);
        }

        if (query.LanguageId.HasValue)
        {
            submissionsQuery = submissionsQuery.Where(s => s.LanguageId == query.LanguageId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim();
            submissionsQuery = submissionsQuery.Where(s => s.Status == status);
        }

        var total = await submissionsQuery.CountAsync(ct);
        var items = await submissionsQuery
            .OrderByDescending(s => s.SubmittedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(s => new SubmissionListItemDto(
                s.Id,
                s.Code,
                s.UserId,
                s.ProblemId,
                s.Problem.Code,
                s.Problem.Title,
                s.LanguageId,
                s.Language.Name,
                s.SourceCode,
                s.Status,
                s.ExecutionTimeMs,
                s.MemoryUsedKb,
                s.CompileOutput,
                s.ErrorMessage,
                s.IsOvertime,
                s.SubmittedAt,
                s.JudgedAt))
            .ToListAsync(ct);

        return PaginatedResult<SubmissionListItemDto>.Create(items, total, page, pageSize);
    }

    public async Task<SubmissionDetailDto> GetSubmissionDetailAsync(
        Guid submissionId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var submission = await db.Submissions
            .AsNoTracking()
            .Include(s => s.Problem)
            .Include(s => s.Language)
            .FirstOrDefaultAsync(s => s.Id == submissionId, ct);

        if (submission is null)
        {
            throw new NotFoundException("Không tìm thấy bài nộp.", "SUBMISSION_NOT_FOUND");
        }

        if (submission.UserId != currentUserId && !isAdmin)
        {
            throw new ForbiddenException("Bạn không có quyền xem chi tiết bài nộp của người khác.");
        }

        var testResults = await db.SubmissionTestResults
            .AsNoTracking()
            .Include(r => r.TestCase)
            .Where(r => r.SubmissionId == submission.Id)
            .OrderBy(r => r.TestCase.OrderIndex)
            .ToListAsync(ct);

        // BR-18: Chỉ trả về chi tiết input/expected/actual của Sample Test Case cho Client.
        var sampleTestResults = testResults
            .Where(r => r.TestCase.IsSample)
            .Select(r => new SubmissionSampleTestResultDto(
                r.Id,
                r.SubmissionId,
                r.TestCaseId,
                true,
                r.TestCase.OrderIndex,
                r.Status,
                r.ExecutionTimeMs,
                r.MemoryUsedKb,
                r.TestCase.Input,
                r.TestCase.ExpectedOutput,
                r.ActualOutput,
                r.Stderr))
            .ToList();

        var hiddenResults = testResults.Where(r => !r.TestCase.IsSample).ToList();
        var hiddenSummary = new HiddenTestSummaryDto(
            TotalHidden: hiddenResults.Count,
            PassedHidden: hiddenResults.Count(r => r.Status == "Accepted"));

        return new SubmissionDetailDto(
            submission.Id,
            submission.Code,
            submission.UserId,
            submission.ProblemId,
            submission.Problem.Code,
            submission.Problem.Title,
            submission.LanguageId,
            submission.Language.Name,
            submission.SourceCode,
            submission.Status,
            submission.ExecutionTimeMs,
            submission.MemoryUsedKb,
            submission.CompileOutput,
            submission.ErrorMessage,
            submission.IsOvertime,
            submission.SubmittedAt,
            submission.JudgedAt,
            sampleTestResults,
            hiddenSummary);
    }

    private async Task<(Problem Problem, ProgrammingLanguage Language)> ValidateProblemAndLanguageAsync(
        Guid userId,
        Guid problemId,
        Guid languageId,
        CancellationToken ct)
    {
        var problem = await db.Problems
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == problemId && p.IsPublished, ct)
            ?? throw new NotFoundException("Không tìm thấy bài tập lập trình.", "PROBLEM_NOT_FOUND");

        await EnsureProblemAccessAsync(userId, problem.Id, ct);

        if (string.Equals(problem.ProblemType, "FrontendUI", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(
                "Bài tập giao diện FrontendUI không hỗ trợ chấm qua Judge0.",
                400,
                "UNSUPPORTED_PROBLEM_TYPE");
        }

        var problemLang = await db.ProblemLanguages
            .AsNoTracking()
            .Include(pl => pl.Language)
            .FirstOrDefaultAsync(pl => pl.ProblemId == problemId && pl.LanguageId == languageId, ct);

        if (problemLang is null || !problemLang.Language.IsActive)
        {
            throw new AppException(
                "Ngôn ngữ lập trình không thuộc danh sách cho phép của bài tập (BR-16).",
                400,
                "LANGUAGE_NOT_ALLOWED");
        }

        return (problem, problemLang.Language);
    }

    private async Task EnsureAttemptStartedIfRequiredAsync(Guid userId, Problem problem, CancellationToken ct)
    {
        if (problem.Scope != "Practice" || problem.AttemptDurationMinutes is not > 0)
        {
            return;
        }

        var isSolved = await db.UserSolvedProblems
            .AsNoTracking()
            .AnyAsync(sp => sp.UserId == userId && sp.ProblemId == problem.Id, ct);
        if (isSolved)
        {
            return;
        }

        var hasStarted = await db.ProblemAttempts
            .AsNoTracking()
            .AnyAsync(a => a.UserId == userId && a.ProblemId == problem.Id, ct);

        if (!hasStarted)
        {
            throw new AppException("Vui lòng bấm \"Bắt đầu làm\" trước khi thực hiện bài tập.", 400, "ATTEMPT_NOT_STARTED");
        }
    }

    private async Task<bool> CheckAttemptAndOvertimeAsync(Guid userId, Problem problem, CancellationToken ct)
    {
        if (problem.Scope != "Practice" || problem.AttemptDurationMinutes is not > 0)
        {
            return false;
        }

        // Bài đã giải trước đó làm lại không áp dụng giới hạn thời gian.
        var isSolved = await db.UserSolvedProblems
            .AsNoTracking()
            .AnyAsync(sp => sp.UserId == userId && sp.ProblemId == problem.Id, ct);
        if (isSolved)
        {
            return false;
        }

        var attempt = await db.ProblemAttempts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.UserId == userId && a.ProblemId == problem.Id, ct)
            ?? throw new AppException("Vui lòng bấm \"Bắt đầu làm\" trước khi nộp bài.", 400, "ATTEMPT_NOT_STARTED");

        return DateTimeOffset.UtcNow > attempt.DeadlineAt;
    }

    private async Task EnsureProblemAccessAsync(
        Guid? userId,
        Guid problemId,
        CancellationToken ct)
    {
        var access = await db.EvaluateProblemAccessAsync(userId, problemId, ct);
        if (access.CanAccess)
        {
            return;
        }

        if (access.IsHiddenOrNotFound || access.ErrorCode == "CONTEST_NOT_STARTED")
        {
            throw new NotFoundException("Không tìm thấy bài tập lập trình.", "PROBLEM_NOT_FOUND");
        }

        throw new ForbiddenException(
            access.LockReason ?? "Bạn chưa có quyền truy cập bài tập này.",
            access.ErrorCode ?? "FORBIDDEN");
    }

    internal static string GenerateSubmissionCode(DateTimeOffset now)
    {
        var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
        return $"SUB-{now:yyMM}-{suffix}";
    }
}
