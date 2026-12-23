using CodeLearn.Judge.Data;
using CodeLearn.Judge.DTOs.Admin;
using CodeLearn.Judge.DTOs.Client;
using CodeLearn.Judge.Entities;
using CodeLearn.Judge.Services.Judge;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CodeLearn.Judge.Services.Admin;

public sealed class AdminJudgeService(IJudgeDbContext db, IJudge0Client judge0Client, IRedisCacheService cache) : IAdminJudgeService
{
    public async Task<IReadOnlyList<AdminProblemDto>> GetProblemsAsync(
        string? search = null,
        Guid? categoryId = null,
        string? difficulty = null,
        string? scope = null,
        CancellationToken ct = default)
    {
        var query = db.Problems.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(p => p.Title.ToLower().Contains(term) || p.Code.ToLower().Contains(term));
        }

        if (categoryId.HasValue)
        {
            query = query.Where(p => p.CategoryId == categoryId.Value);
        }

        if (!string.IsNullOrWhiteSpace(difficulty))
        {
            var diff = difficulty.Trim();
            query = query.Where(p => p.Difficulty == diff);
        }

        if (!string.IsNullOrWhiteSpace(scope))
        {
            var normalizedScope = NormalizeProblemScope(scope);
            query = query.Where(p => p.Scope == normalizedScope);
        }

        var problems = await query.OrderByDescending(p => p.CreatedAt).Take(500).ToListAsync(ct);
        var problemIds = problems.Select(p => p.Id).ToList();

        var categoryNames = await db.GetCategoryNamesAsync(
            problems.Select(p => p.CategoryId).Distinct().ToList(),
            ct);

        var langLinks = await db.ProblemLanguages
            .AsNoTracking()
            .Where(pl => problemIds.Contains(pl.ProblemId))
            .ToListAsync(ct);

        var langByProblem = langLinks
            .GroupBy(pl => pl.ProblemId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<Guid>)g.Select(x => x.LanguageId).ToList());

        var tcCounts = await db.TestCases
            .AsNoTracking()
            .Where(tc => problemIds.Contains(tc.ProblemId))
            .GroupBy(tc => tc.ProblemId)
            .Select(g => new { ProblemId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ProblemId, x => x.Count, ct);

        var subCounts = await db.Submissions
            .AsNoTracking()
            .Where(s => problemIds.Contains(s.ProblemId))
            .GroupBy(s => s.ProblemId)
            .Select(g => new { ProblemId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ProblemId, x => x.Count, ct);

        return problems.Select(p =>
        {
            var langIds = langByProblem.GetValueOrDefault(p.Id, []);
            return new AdminProblemDto(
                p.Id,
                p.CategoryId,
                categoryNames.GetValueOrDefault(p.CategoryId, "—"),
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
                langIds,
                langIds.Count,
                tcCounts.GetValueOrDefault(p.Id, 0),
                subCounts.GetValueOrDefault(p.Id, 0),
                p.Scope);
        }).ToList();
    }

    public async Task<AdminProblemDto> CreateProblemAsync(
        Guid adminUserId,
        UpsertProblemRequest req,
        CancellationToken ct = default)
    {
        if (!await db.CategoryExistsAsync(req.CategoryId, ct))
        {
            throw new NotFoundException("Không tìm thấy danh mục môn học.", "CATEGORY_NOT_FOUND");
        }

        if (req.LessonId.HasValue && !await db.LessonExistsAsync(req.LessonId.Value, ct))
        {
            throw new NotFoundException("Không tìm thấy bài học liên kết.", "LESSON_NOT_FOUND");
        }

        var title = req.Title?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(title) || title.Length > 255)
        {
            throw new AppException("Tiêu đề bài tập phải từ 1 đến 255 ký tự.", 400, "VALIDATION_ERROR");
        }

        var difficulty = JudgeInputValidator.NormalizeDifficulty(req.Difficulty);
        var problemType = JudgeInputValidator.NormalizeProblemType(req.ProblemType);
        var timeLimitMs = req.TimeLimitMs > 0 ? req.TimeLimitMs : 2000;
        var memoryLimitKb = req.MemoryLimitKb > 0 ? req.MemoryLimitKb : 262144;

        var code = string.IsNullOrWhiteSpace(req.Code)
            ? await GenerateNextProblemCodeAsync(ct)
            : req.Code.Trim().ToUpperInvariant();

        if (code.Length > 30)
        {
            throw new AppException("Mã bài tập tối đa 30 ký tự.", 400, "VALIDATION_ERROR");
        }

        if (await db.Problems.AnyAsync(p => p.Code == code, ct))
        {
            throw new ConflictException($"Mã bài tập \"{code}\" đã tồn tại.", "PROBLEM_CODE_EXISTS");
        }

        var slug = string.IsNullOrWhiteSpace(req.Slug)
            ? JudgeInputValidator.GenerateSlug($"{code}-{title}")
            : JudgeInputValidator.GenerateSlug(req.Slug);

        if (string.IsNullOrWhiteSpace(slug))
        {
            slug = code.ToLowerInvariant();
        }

        if (await db.Problems.AnyAsync(p => p.Slug == slug, ct))
        {
            slug = $"{slug}-{Guid.NewGuid().ToString("N")[..6]}";
        }

        var languageIds = await ResolveProblemLanguageIdsAsync(req.CategoryId, req.LanguageIds, ct);

        var resolvedScope = ResolveCreateProblemScope(req.Scope, req.LessonId);

        var problem = new Problem
        {
            CategoryId = req.CategoryId,
            Scope = resolvedScope,
            LessonId = resolvedScope == "Lesson" ? req.LessonId : null,
            Code = code,
            Title = title,
            Slug = slug,
            DescriptionMarkdown = req.DescriptionMarkdown ?? string.Empty,
            Difficulty = difficulty,
            TimeLimitMs = timeLimitMs,
            MemoryLimitKb = memoryLimitKb,
            ProblemType = problemType,
            SqlInitScript = problemType == "DatabaseSQL" && !string.IsNullOrWhiteSpace(req.SqlInitScript)
                ? req.SqlInitScript.Trim()
                : null,
            AttemptDurationMinutes = req.AttemptDurationMinutes is > 0 ? req.AttemptDurationMinutes : null,
            IsPublished = req.IsPublished,
            CreatedBy = adminUserId
        };

        db.Problems.Add(problem);
        await using var tx = db.Database is not null && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            await db.SaveChangesAsync(ct);
            await SyncProblemLanguagesAsync(problem.Id, languageIds, req.StarterCodes, ct);

            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException($"Mã hoặc đường dẫn bài tập \"{problem.Code}\" đã tồn tại.", "PROBLEM_CODE_EXISTS");
        }

        return await BuildAdminProblemDtoAsync(problem.Id, ct);
    }

    public async Task<AdminProblemDto> UpdateProblemAsync(
        Guid problemId,
        UpsertProblemRequest req,
        CancellationToken ct = default)
    {
        var problem = await db.Problems.FirstOrDefaultAsync(p => p.Id == problemId, ct)
            ?? throw new NotFoundException("Không tìm thấy bài tập lập trình.", "PROBLEM_NOT_FOUND");

        if (!await db.CategoryExistsAsync(req.CategoryId, ct))
        {
            throw new NotFoundException("Không tìm thấy danh mục môn học.", "CATEGORY_NOT_FOUND");
        }

        if (req.LessonId.HasValue && !await db.LessonExistsAsync(req.LessonId.Value, ct))
        {
            throw new NotFoundException("Không tìm thấy bài học liên kết.", "LESSON_NOT_FOUND");
        }

        var title = req.Title?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(title) || title.Length > 255)
        {
            throw new AppException("Tiêu đề bài tập phải từ 1 đến 255 ký tự.", 400, "VALIDATION_ERROR");
        }

        var difficulty = JudgeInputValidator.NormalizeDifficulty(req.Difficulty);
        var problemType = JudgeInputValidator.NormalizeProblemType(req.ProblemType);
        var timeLimitMs = req.TimeLimitMs > 0 ? req.TimeLimitMs : 2000;
        var memoryLimitKb = req.MemoryLimitKb > 0 ? req.MemoryLimitKb : problem.MemoryLimitKb;

        var hasSubmissions = await db.Submissions.AsNoTracking().AnyAsync(s => s.ProblemId == problemId, ct);
        if (hasSubmissions)
        {
            if (!string.IsNullOrWhiteSpace(req.Code) &&
                !string.Equals(req.Code.Trim().ToUpperInvariant(), problem.Code, StringComparison.Ordinal))
            {
                throw new ConflictException(
                    "Bài tập đã có lượt nộp bài, không thể thay đổi mã bài tập.",
                    "PROBLEM_HAS_SUBMISSIONS");
            }
            if (!string.Equals(difficulty, problem.Difficulty, StringComparison.Ordinal))
            {
                throw new ConflictException(
                    "Bài tập đã có lượt nộp bài, không thể thay đổi độ khó để tránh sai lệch điểm tích lũy.",
                    "PROBLEM_HAS_SUBMISSIONS");
            }
            if (!string.Equals(problemType, problem.ProblemType, StringComparison.Ordinal))
            {
                throw new ConflictException(
                    "Bài tập đã có lượt nộp bài, không thể thay đổi loại bài tập.",
                    "PROBLEM_HAS_SUBMISSIONS");
            }
            if (timeLimitMs != problem.TimeLimitMs || memoryLimitKb != problem.MemoryLimitKb)
            {
                throw new ConflictException(
                    "Bài tập đã có lượt nộp bài, không thể thay đổi giới hạn thời gian hoặc bộ nhớ.",
                    "PROBLEM_HAS_SUBMISSIONS");
            }
            if ((problem.LessonId is null) != (req.LessonId is null))
            {
                throw new ConflictException(
                    "Bài tập đã có lượt nộp bài, không thể chuyển đổi giữa kho bài tập và bài học.",
                    "PROBLEM_HAS_SUBMISSIONS");
            }
        }

        if (!string.IsNullOrWhiteSpace(req.Code))
        {
            var newCode = req.Code.Trim().ToUpperInvariant();
            if (newCode.Length > 30)
            {
                throw new AppException("Mã bài tập tối đa 30 ký tự.", 400, "VALIDATION_ERROR");
            }
            if (newCode != problem.Code && await db.Problems.AnyAsync(p => p.Code == newCode && p.Id != problemId, ct))
            {
                throw new ConflictException($"Mã bài tập \"{newCode}\" đã tồn tại.", "PROBLEM_CODE_EXISTS");
            }
            problem.Code = newCode;
        }

        var desiredSlug = string.IsNullOrWhiteSpace(req.Slug)
            ? JudgeInputValidator.GenerateSlug($"{problem.Code}-{title}")
            : JudgeInputValidator.GenerateSlug(req.Slug);

        if (!string.IsNullOrWhiteSpace(desiredSlug) && desiredSlug != problem.Slug)
        {
            if (await db.Problems.AnyAsync(p => p.Slug == desiredSlug && p.Id != problemId, ct))
            {
                desiredSlug = $"{desiredSlug}-{Guid.NewGuid().ToString("N")[..6]}";
            }
            problem.Slug = desiredSlug;
        }

        var languageIds = await ResolveProblemLanguageIdsAsync(req.CategoryId, req.LanguageIds, ct);

        if (hasSubmissions)
        {
            var usedLanguageIds = await db.Submissions
                .AsNoTracking()
                .Where(s => s.ProblemId == problemId)
                .Select(s => s.LanguageId)
                .Distinct()
                .ToListAsync(ct);

            if (usedLanguageIds.Any(id => !languageIds.Contains(id)))
            {
                throw new ConflictException(
                    "Không thể gỡ bỏ ngôn ngữ lập trình đã có học viên nộp bài.",
                    "PROBLEM_LANGUAGE_IN_USE");
            }
        }

        problem.CategoryId = req.CategoryId;
        var nextScope = ResolveUpdateProblemScope(problem, req.Scope, req.LessonId);
        if (!string.Equals(nextScope, problem.Scope, StringComparison.Ordinal))
        {
            if (hasSubmissions)
            {
                throw new ConflictException(
                    "Bài tập đã có lượt nộp bài, không thể thay đổi phạm vi sử dụng.",
                    "PROBLEM_HAS_SUBMISSIONS");
            }
            if (await db.ContestProblems.AnyAsync(cp => cp.ProblemId == problemId, ct))
            {
                throw new ConflictException(
                    "Bài tập đang nằm trong kỳ thi, không thể đổi sang phạm vi khác.",
                    "PROBLEM_IN_CONTEST");
            }
            if (problem.LessonId.HasValue || await db.IsProblemAttachedToLessonAsync(problemId, ct))
            {
                throw new ConflictException(
                    "Bài tập đang được gắn vào bài học, không thể đổi sang phạm vi khác.",
                    "PROBLEM_IN_LESSON");
            }
        }
        problem.Scope = nextScope;
        problem.LessonId = nextScope == "Lesson" ? req.LessonId : null;
        problem.Title = title;
        problem.DescriptionMarkdown = req.DescriptionMarkdown ?? string.Empty;
        problem.Difficulty = difficulty;
        problem.TimeLimitMs = timeLimitMs;
        problem.MemoryLimitKb = memoryLimitKb;
        problem.ProblemType = problemType;
        problem.SqlInitScript = problemType == "DatabaseSQL" && !string.IsNullOrWhiteSpace(req.SqlInitScript)
            ? req.SqlInitScript.Trim()
            : null;
        if (!hasSubmissions)
        {
            problem.AttemptDurationMinutes = req.AttemptDurationMinutes is > 0 ? req.AttemptDurationMinutes : null;
        }
        problem.IsPublished = req.IsPublished;

        await using var tx = db.Database is not null && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            await db.SaveChangesAsync(ct);
            await SyncProblemLanguagesAsync(problem.Id, languageIds, req.StarterCodes, ct);

            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException($"Mã hoặc đường dẫn bài tập \"{problem.Code}\" đã tồn tại.", "PROBLEM_CODE_EXISTS");
        }

        return await BuildAdminProblemDtoAsync(problem.Id, ct);
    }

    public async Task<AdminProblemDto> UpdateProblemPublishAsync(
        Guid problemId,
        bool isPublished,
        CancellationToken ct = default)
    {
        var problem = await db.Problems.FirstOrDefaultAsync(p => p.Id == problemId, ct)
            ?? throw new NotFoundException("Không tìm thấy bài tập lập trình.", "PROBLEM_NOT_FOUND");

        problem.IsPublished = isPublished;
        await db.SaveChangesAsync(ct);

        return await BuildAdminProblemDtoAsync(problem.Id, ct);
    }

    public async Task DeleteProblemAsync(Guid problemId, CancellationToken ct = default)
    {
        var problem = await db.Problems.FirstOrDefaultAsync(p => p.Id == problemId, ct)
            ?? throw new NotFoundException("Không tìm thấy bài tập lập trình.", "PROBLEM_NOT_FOUND");

        if (await db.Submissions.AnyAsync(s => s.ProblemId == problemId, ct))
        {
            throw new ConflictException(
                "Bài tập đã có lượt nộp bài của học viên, không thể xóa cứng. Vui lòng chuyển sang trạng thái Ẩn.",
                "PROBLEM_HAS_SUBMISSIONS");
        }

        if (await db.ContestProblems.AnyAsync(cp => cp.ProblemId == problemId, ct))
        {
            throw new ConflictException(
                "Bài tập đang thuộc một kỳ thi, không thể xóa cứng. Vui lòng gỡ khỏi kỳ thi trước.",
                "PROBLEM_IN_CONTEST");
        }

        db.Problems.Remove(problem);
        await db.SaveChangesAsync(ct);
    }

    public async Task<AdminProblemDto> CloneProblemAsync(
        Guid adminUserId,
        Guid sourceProblemId,
        CloneProblemRequest req,
        CancellationToken ct = default)
    {
        var targetScope = NormalizeProblemScope(req.TargetScope);
        if (req.LessonId.HasValue && targetScope != "Lesson")
        {
            throw new AppException("Chỉ bài tập phạm vi Lesson mới được gắn trực tiếp vào bài học.", 400, "VALIDATION_ERROR");
        }
        if (req.LessonId.HasValue && !await db.LessonExistsAsync(req.LessonId.Value, ct))
        {
            throw new NotFoundException("Không tìm thấy bài học liên quan.", "LESSON_NOT_FOUND");
        }

        var source = await db.Problems
            .AsNoTracking()
            .Include(p => p.ProblemLanguages)
            .Include(p => p.TestCases)
            .FirstOrDefaultAsync(p => p.Id == sourceProblemId, ct)
            ?? throw new NotFoundException("Không tìm thấy bài tập nguồn để nhân bản.", "PROBLEM_NOT_FOUND");

        var title = string.IsNullOrWhiteSpace(req.Title) ? source.Title : req.Title.Trim();
        if (title.Length > 255)
        {
            throw new AppException("Tiêu đề bài tập tối đa 255 ký tự.", 400, "VALIDATION_ERROR");
        }

        var code = await GenerateClonedProblemCodeAsync(source.Code, ct);
        var slug = JudgeInputValidator.GenerateSlug($"{code}-{title}");
        if (string.IsNullOrWhiteSpace(slug))
        {
            slug = code.ToLowerInvariant();
        }
        if (await db.Problems.AnyAsync(p => p.Slug == slug, ct))
        {
            slug = $"{slug}-{Guid.NewGuid().ToString("N")[..6]}";
        }

        var cloned = new Problem
        {
            CategoryId = source.CategoryId,
            Scope = targetScope,
            LessonId = targetScope == "Lesson" ? req.LessonId : null,
            Code = code,
            Title = title,
            Slug = slug,
            DescriptionMarkdown = source.DescriptionMarkdown,
            Difficulty = source.Difficulty,
            TimeLimitMs = source.TimeLimitMs,
            MemoryLimitKb = source.MemoryLimitKb,
            ProblemType = source.ProblemType,
            SqlInitScript = source.SqlInitScript,
            AttemptDurationMinutes = targetScope == "Practice" ? source.AttemptDurationMinutes : null,
            IsPublished = source.IsPublished,
            CreatedBy = adminUserId
        };

        db.Problems.Add(cloned);
        await using var tx = db.Database is not null && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(ct)
            : null;

        await db.SaveChangesAsync(ct);

        foreach (var pl in source.ProblemLanguages)
        {
            db.ProblemLanguages.Add(new ProblemLanguage
            {
                ProblemId = cloned.Id,
                LanguageId = pl.LanguageId,
                StarterCode = pl.StarterCode
            });
        }

        foreach (var tc in source.TestCases.OrderBy(t => t.OrderIndex))
        {
            db.TestCases.Add(new TestCase
            {
                ProblemId = cloned.Id,
                Input = tc.Input,
                ExpectedOutput = tc.ExpectedOutput,
                IsSample = tc.IsSample,
                Explanation = tc.Explanation,
                OrderIndex = tc.OrderIndex
            });
        }

        await db.SaveChangesAsync(ct);
        if (tx is not null)
        {
            await tx.CommitAsync(ct);
        }

        return await BuildAdminProblemDtoAsync(cloned.Id, ct);
    }

    private static string NormalizeProblemScope(string rawScope)
    {
        return rawScope.Trim().ToLowerInvariant() switch
        {
            "practice" => "Practice",
            "lesson" => "Lesson",
            "contest" => "Contest",
            _ => throw new AppException("Phạm vi bài tập phải là Practice, Lesson hoặc Contest.", 400, "VALIDATION_ERROR")
        };
    }

    private static string ResolveCreateProblemScope(string? rawScope, Guid? lessonId)
    {
        if (string.IsNullOrWhiteSpace(rawScope))
        {
            return lessonId.HasValue ? "Lesson" : "Practice";
        }

        var normalized = NormalizeProblemScope(rawScope);
        if (lessonId.HasValue && normalized != "Lesson")
        {
            throw new AppException("Bài tập gắn với bài học phải có phạm vi Lesson.", 400, "VALIDATION_ERROR");
        }
        return normalized;
    }

    private static string ResolveUpdateProblemScope(Problem existing, string? rawScope, Guid? lessonId)
    {
        if (string.IsNullOrWhiteSpace(rawScope))
        {
            if (lessonId.HasValue) return "Lesson";
            return existing.Scope == "Contest" ? "Contest" : "Practice";
        }

        var normalized = NormalizeProblemScope(rawScope);
        if (lessonId.HasValue && normalized != "Lesson")
        {
            throw new AppException("Bài tập gắn với bài học phải có phạm vi Lesson.", 400, "VALIDATION_ERROR");
        }
        return normalized;
    }

    private async Task<string> GenerateClonedProblemCodeAsync(string sourceCode, CancellationToken ct)
    {
        var baseCode = sourceCode.Length > 20 ? sourceCode[..20] : sourceCode;
        for (var i = 0; i < 5; i++)
        {
            var suffix = Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();
            var candidate = $"{baseCode}-C{suffix}";
            if (!await db.Problems.AnyAsync(p => p.Code == candidate, ct))
            {
                return candidate;
            }
        }
        return $"CL-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
    }

    public async Task<IReadOnlyList<ProgrammingLanguageDto>> GetLanguagesAsync(CancellationToken ct = default)
    {
        return await db.ProgrammingLanguages
            .AsNoTracking()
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
    }

    public async Task<IReadOnlyList<Judge0CatalogLanguageDto>> GetJudge0LanguageCatalogAsync(CancellationToken ct = default)
    {
        var liveLanguages = await judge0Client.GetLanguagesAsync(ct);
        return liveLanguages
            .Select(MapJudge0CatalogLanguage)
            .ToList();
    }

    private static Judge0CatalogLanguageDto MapJudge0CatalogLanguage(Judge0LanguageItem item)
    {
        var lower = item.Name.ToLowerInvariant();

        var (code, monaco, template) = lower switch
        {
            var n when n.StartsWith("python") => (
                "python",
                "python",
                "import sys\n\ndef solve():\n    # Viết mã giải của bạn tại đây\n    pass\n\nif __name__ == \"__main__\":\n    solve()\n"),
            var n when n.StartsWith("javascript") => (
                "javascript",
                "javascript",
                "const fs = require('fs');\nconst input = fs.readFileSync(0, 'utf8').trim();\n\n// Viết mã giải của bạn tại đây\n"),
            var n when n.StartsWith("typescript") => (
                "typescript",
                "typescript",
                "declare const require: (id: string) => { readFileSync: (fd: number, enc: string) => string };\nconst fs = require('fs');\nconst input: string = fs.readFileSync(0, 'utf8').trim();\n\n// Viết mã giải của bạn tại đây\n"),
            var n when n.StartsWith("java ") || n == "java" || n.StartsWith("java (") => (
                "java",
                "java",
                "import java.util.*;\n\npublic class Main {\n    public static void main(String[] args) {\n        Scanner sc = new Scanner(System.in);\n        // Viết mã giải của bạn tại đây\n    }\n}\n"),
            var n when n.StartsWith("c#") => (
                "csharp",
                "csharp",
                "using System;\n\npublic class Program {\n    public static void Main() {\n        // Viết mã giải của bạn tại đây\n    }\n}\n"),
            var n when n.StartsWith("c++") => (
                "cpp",
                "cpp",
                "#include <bits/stdc++.h>\nusing namespace std;\n\nint main() {\n    ios::sync_with_stdio(false);\n    cin.tie(nullptr);\n    // Viết mã giải của bạn tại đây\n    return 0;\n}\n"),
            var n when n.StartsWith("c (") || n == "c" => (
                "c",
                "c",
                "#include <stdio.h>\n\nint main(void) {\n    // Viết mã giải của bạn tại đây\n    return 0;\n}\n"),
            var n when n.StartsWith("go ") || n.StartsWith("go (") || n == "go" => (
                "go",
                "go",
                "package main\n\nimport \"fmt\"\n\nfunc main() {\n    // Viết mã giải của bạn tại đây\n    _ = fmt.Sprint\n}\n"),
            var n when n.StartsWith("rust") => (
                "rust",
                "rust",
                "use std::io::{self, Read};\n\nfn main() {\n    let mut input = String::new();\n    let _ = io::stdin().read_to_string(&mut input);\n    // Viết mã giải của bạn tại đây\n}\n"),
            var n when n.StartsWith("kotlin") => (
                "kotlin",
                "kotlin",
                "fun main() {\n    // Viết mã giải của bạn tại đây\n}\n"),
            var n when n.StartsWith("php") => (
                "php",
                "php",
                "<?php\n// Viết mã giải của bạn tại đây\n"),
            var n when n.StartsWith("swift") => (
                "swift",
                "swift",
                "import Foundation\n\n// Viết mã giải của bạn tại đây\n"),
            var n when n.StartsWith("sql") => (
                "sql_sqlite",
                "sql",
                "-- Viết câu truy vấn SQL của bạn tại đây\nSELECT * FROM users;\n"),
            var n when n.StartsWith("bash") => (
                "bash",
                "shell",
                "#!/bin/bash\n# Viết lệnh xử lý tại đây\n"),
            var n when n.StartsWith("ruby") => (
                "ruby",
                "ruby",
                "# Viết mã giải của bạn tại đây\nputs \"Hello, CodeLearn!\"\n"),
            var n when n.StartsWith("dart") => (
                "dart",
                "dart",
                "void main() {\n  // Viết mã giải của bạn tại đây\n}\n"),
            var n when n.StartsWith("scala") => (
                "scala",
                "scala",
                "object Main extends App {\n  // Viết mã giải của bạn tại đây\n}\n"),
            _ => (
                $"lang_{item.Id}",
                "plaintext",
                "// Viết mã giải của bạn tại đây\n")
        };

        return new Judge0CatalogLanguageDto(item.Id, item.Name, code, monaco, template);
    }

    public async Task<ProgrammingLanguageDto> CreateLanguageAsync(
        UpsertLanguageRequest req,
        CancellationToken ct = default)
    {
        var code = req.Code?.Trim().ToLowerInvariant() ?? string.Empty;
        var name = req.Name?.Trim() ?? string.Empty;
        var monaco = req.MonacoLanguage?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(code) || code.Length > 30)
        {
            throw new AppException("Mã ngôn ngữ phải từ 1 đến 30 ký tự.", 400, "VALIDATION_ERROR");
        }
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
        {
            throw new AppException("Tên ngôn ngữ phải từ 1 đến 100 ký tự.", 400, "VALIDATION_ERROR");
        }
        if (req.Judge0LanguageId <= 0)
        {
            throw new AppException("Judge0 Language ID phải lớn hơn 0.", 400, "VALIDATION_ERROR");
        }
        if (string.IsNullOrWhiteSpace(monaco) || monaco.Length > 50)
        {
            throw new AppException("Monaco Language không hợp lệ.", 400, "VALIDATION_ERROR");
        }
        if (await db.ProgrammingLanguages.AnyAsync(l => l.Code == code, ct))
        {
            throw new ConflictException($"Mã ngôn ngữ \"{code}\" đã tồn tại.", "LANGUAGE_CODE_EXISTS");
        }

        var lang = new ProgrammingLanguage
        {
            Code = code,
            Name = name,
            Judge0LanguageId = req.Judge0LanguageId,
            MonacoLanguage = monaco,
            DefaultTemplate = req.DefaultTemplate ?? string.Empty,
            IsActive = req.IsActive
        };

        db.ProgrammingLanguages.Add(lang);
        await db.SaveChangesAsync(ct);
        await cache.DeleteAsync(RedisCacheKeys.ActiveLanguages);

        return new ProgrammingLanguageDto(
            lang.Id,
            lang.Code,
            lang.Name,
            lang.Judge0LanguageId,
            lang.MonacoLanguage,
            lang.DefaultTemplate,
            lang.IsActive);
    }

    public async Task<ProgrammingLanguageDto> UpdateLanguageAsync(
        Guid languageId,
        UpsertLanguageRequest req,
        CancellationToken ct = default)
    {
        var lang = await db.ProgrammingLanguages.FirstOrDefaultAsync(l => l.Id == languageId, ct)
            ?? throw new NotFoundException("Không tìm thấy ngôn ngữ lập trình.", "LANGUAGE_NOT_FOUND");

        var code = req.Code?.Trim().ToLowerInvariant() ?? string.Empty;
        var name = req.Name?.Trim() ?? string.Empty;
        var monaco = req.MonacoLanguage?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(code) || code.Length > 30)
        {
            throw new AppException("Mã ngôn ngữ phải từ 1 đến 30 ký tự.", 400, "VALIDATION_ERROR");
        }
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
        {
            throw new AppException("Tên ngôn ngữ phải từ 1 đến 100 ký tự.", 400, "VALIDATION_ERROR");
        }
        if (req.Judge0LanguageId <= 0)
        {
            throw new AppException("Judge0 Language ID phải lớn hơn 0.", 400, "VALIDATION_ERROR");
        }
        if (string.IsNullOrWhiteSpace(monaco) || monaco.Length > 50)
        {
            throw new AppException("Monaco Language không hợp lệ.", 400, "VALIDATION_ERROR");
        }
        if (code != lang.Code && await db.ProgrammingLanguages.AnyAsync(l => l.Code == code && l.Id != languageId, ct))
        {
            throw new ConflictException($"Mã ngôn ngữ \"{code}\" đã tồn tại.", "LANGUAGE_CODE_EXISTS");
        }

        lang.Code = code;
        lang.Name = name;
        lang.Judge0LanguageId = req.Judge0LanguageId;
        lang.MonacoLanguage = monaco;
        lang.DefaultTemplate = req.DefaultTemplate ?? string.Empty;
        lang.IsActive = req.IsActive;

        await db.SaveChangesAsync(ct);
        await cache.DeleteAsync(RedisCacheKeys.ActiveLanguages);

        return new ProgrammingLanguageDto(
            lang.Id,
            lang.Code,
            lang.Name,
            lang.Judge0LanguageId,
            lang.MonacoLanguage,
            lang.DefaultTemplate,
            lang.IsActive);
    }

    public async Task<ProgrammingLanguageDto> UpdateLanguageActiveAsync(
        Guid languageId,
        bool isActive,
        CancellationToken ct = default)
    {
        var lang = await db.ProgrammingLanguages.FirstOrDefaultAsync(l => l.Id == languageId, ct)
            ?? throw new NotFoundException("Không tìm thấy ngôn ngữ lập trình.", "LANGUAGE_NOT_FOUND");

        lang.IsActive = isActive;
        await db.SaveChangesAsync(ct);
        await cache.DeleteAsync(RedisCacheKeys.ActiveLanguages);

        return new ProgrammingLanguageDto(
            lang.Id,
            lang.Code,
            lang.Name,
            lang.Judge0LanguageId,
            lang.MonacoLanguage,
            lang.DefaultTemplate,
            lang.IsActive);
    }

    public async Task<IReadOnlyList<AdminTestCaseDto>> GetTestCasesAsync(
        Guid? problemId = null,
        CancellationToken ct = default)
    {
        var query = db.TestCases.AsNoTracking();
        if (problemId.HasValue)
        {
            query = query.Where(tc => tc.ProblemId == problemId.Value);
        }

        return await query
            .OrderBy(tc => tc.OrderIndex)
            .Select(tc => new AdminTestCaseDto(
                tc.Id,
                tc.ProblemId,
                tc.Problem.Code,
                tc.Problem.Title,
                tc.Input,
                tc.ExpectedOutput,
                tc.IsSample,
                tc.Explanation,
                tc.OrderIndex))
            .ToListAsync(ct);
    }

    public async Task<AdminTestCaseDto> CreateTestCaseAsync(UpsertTestCaseRequest req, CancellationToken ct = default)
    {
        var problem = await db.Problems.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == req.ProblemId, ct)
            ?? throw new NotFoundException("Không tìm thấy bài tập lập trình.", "PROBLEM_NOT_FOUND");

        if (req.OrderIndex < 1)
        {
            throw new AppException("Thứ tự test case phải lớn hơn hoặc bằng 1.", 400, "VALIDATION_ERROR");
        }

        if (await db.TestCases.AnyAsync(tc => tc.ProblemId == req.ProblemId && tc.OrderIndex == req.OrderIndex, ct))
        {
            throw new ConflictException(
                $"Thứ tự test case #{req.OrderIndex} đã tồn tại trong bài tập này.",
                "TEST_CASE_ORDER_EXISTS");
        }

        var tc = new TestCase
        {
            ProblemId = req.ProblemId,
            Input = req.Input ?? string.Empty,
            ExpectedOutput = req.ExpectedOutput ?? string.Empty,
            IsSample = req.IsSample,
            Explanation = string.IsNullOrWhiteSpace(req.Explanation) ? null : req.Explanation.Trim(),
            OrderIndex = req.OrderIndex
        };

        db.TestCases.Add(tc);
        await db.SaveChangesAsync(ct);

        return new AdminTestCaseDto(
            tc.Id,
            tc.ProblemId,
            problem.Code,
            problem.Title,
            tc.Input,
            tc.ExpectedOutput,
            tc.IsSample,
            tc.Explanation,
            tc.OrderIndex);
    }

    public async Task<AdminTestCaseDto> UpdateTestCaseAsync(
        Guid testCaseId,
        UpsertTestCaseRequest req,
        CancellationToken ct = default)
    {
        var tc = await db.TestCases.FirstOrDefaultAsync(t => t.Id == testCaseId, ct)
            ?? throw new NotFoundException("Không tìm thấy test case.", "TEST_CASE_NOT_FOUND");

        if (req.ProblemId != tc.ProblemId)
        {
            throw new AppException("Không thể chuyển test case sang bài tập khác.", 400, "VALIDATION_ERROR");
        }

        var problem = await db.Problems.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == tc.ProblemId, ct)
            ?? throw new NotFoundException("Không tìm thấy bài tập lập trình.", "PROBLEM_NOT_FOUND");

        if (req.OrderIndex < 1)
        {
            throw new AppException("Thứ tự test case phải lớn hơn hoặc bằng 1.", 400, "VALIDATION_ERROR");
        }

        var nextInput = req.Input ?? string.Empty;
        var nextExpectedOutput = req.ExpectedOutput ?? string.Empty;
        var coreContentChanged = !string.Equals(nextInput, tc.Input, StringComparison.Ordinal) ||
            !string.Equals(nextExpectedOutput, tc.ExpectedOutput, StringComparison.Ordinal) ||
            req.IsSample != tc.IsSample;

        if (coreContentChanged)
        {
            var hasHistory = await db.SubmissionTestResults.AnyAsync(r => r.TestCaseId == testCaseId, ct)
                || await db.Submissions.AnyAsync(s => s.ProblemId == tc.ProblemId, ct);

            if (hasHistory)
            {
                throw new ConflictException(
                    "Test case thuộc bài tập đã có lượt nộp bài, không thể sửa nội dung kiểm thử để bảo toàn lịch sử chấm.",
                    "TEST_CASE_HAS_SUBMISSIONS");
            }
        }

        if (await db.TestCases.AnyAsync(t =>
            t.ProblemId == tc.ProblemId && t.OrderIndex == req.OrderIndex && t.Id != testCaseId, ct))
        {
            throw new ConflictException(
                $"Thứ tự test case #{req.OrderIndex} đã tồn tại trong bài tập này.",
                "TEST_CASE_ORDER_EXISTS");
        }

        tc.Input = nextInput;
        tc.ExpectedOutput = nextExpectedOutput;
        tc.IsSample = req.IsSample;
        tc.Explanation = string.IsNullOrWhiteSpace(req.Explanation) ? null : req.Explanation.Trim();
        tc.OrderIndex = req.OrderIndex;

        await db.SaveChangesAsync(ct);

        return new AdminTestCaseDto(
            tc.Id,
            tc.ProblemId,
            problem.Code,
            problem.Title,
            tc.Input,
            tc.ExpectedOutput,
            tc.IsSample,
            tc.Explanation,
            tc.OrderIndex);
    }

    public async Task DeleteTestCaseAsync(Guid testCaseId, CancellationToken ct = default)
    {
        var tc = await db.TestCases.FirstOrDefaultAsync(t => t.Id == testCaseId, ct)
            ?? throw new NotFoundException("Không tìm thấy test case.", "TEST_CASE_NOT_FOUND");

        var hasHistory = await db.SubmissionTestResults.AnyAsync(r => r.TestCaseId == testCaseId, ct)
            || await db.Submissions.AnyAsync(s => s.ProblemId == tc.ProblemId, ct);

        if (hasHistory)
        {
            throw new ConflictException(
                "Test case thuộc bài tập đã có lượt nộp bài, không thể xóa để bảo toàn lịch sử chấm.",
                "TEST_CASE_HAS_SUBMISSIONS");
        }

        db.TestCases.Remove(tc);
        await db.SaveChangesAsync(ct);
    }

    public async Task<PaginatedResult<AdminSubmissionListItemDto>> GetSubmissionsAsync(
        AdminSubmissionFilterQuery query,
        CancellationToken ct = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var subQuery = db.Submissions.AsNoTracking();

        if (query.UserId.HasValue)
        {
            subQuery = subQuery.Where(s => s.UserId == query.UserId.Value);
        }

        if (query.ProblemId.HasValue)
        {
            subQuery = subQuery.Where(s => s.ProblemId == query.ProblemId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim();
            subQuery = subQuery.Where(s => s.Status == status);
        }

        var total = await subQuery.CountAsync(ct);
        var rows = await subQuery
            .OrderByDescending(s => s.SubmittedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(s => new
            {
                s.Id,
                s.Code,
                s.UserId,
                s.ProblemId,
                ProblemCode = s.Problem.Code,
                ProblemTitle = s.Problem.Title,
                s.LanguageId,
                LanguageName = s.Language.Name,
                s.Status,
                s.ExecutionTimeMs,
                s.MemoryUsedKb,
                s.IsOvertime,
                s.SubmittedAt
            })
            .ToListAsync(ct);

        var userSummaries = await db.GetUserSummariesAsync(
            rows.Select(r => r.UserId).Distinct().ToList(),
            ct);

        var items = rows.Select(r =>
        {
            var user = userSummaries.GetValueOrDefault(r.UserId);
            return new AdminSubmissionListItemDto(
                r.Id,
                r.Code,
                r.UserId,
                user?.FullName ?? "Người dùng",
                user?.Email ?? "—",
                r.ProblemId,
                r.ProblemCode,
                r.ProblemTitle,
                r.LanguageId,
                r.LanguageName,
                r.Status,
                r.ExecutionTimeMs,
                r.MemoryUsedKb,
                r.IsOvertime,
                r.SubmittedAt);
        }).ToList();

        return PaginatedResult<AdminSubmissionListItemDto>.Create(items, total, page, pageSize);
    }

    public async Task<AdminSubmissionDetailDto> GetSubmissionDetailAsync(Guid submissionId, CancellationToken ct = default)
    {
        var submission = await db.Submissions
            .AsNoTracking()
            .Include(s => s.Problem)
            .Include(s => s.Language)
            .FirstOrDefaultAsync(s => s.Id == submissionId, ct)
            ?? throw new NotFoundException("Không tìm thấy bài nộp.", "SUBMISSION_NOT_FOUND");

        var userSummaries = await db.GetUserSummariesAsync([submission.UserId], ct);
        var user = userSummaries.GetValueOrDefault(submission.UserId);

        var testResults = await db.SubmissionTestResults
            .AsNoTracking()
            .Include(r => r.TestCase)
            .Where(r => r.SubmissionId == submissionId)
            .OrderBy(r => r.TestCase.OrderIndex)
            .Select(r => new AdminSubmissionTestResultDto(
                r.Id,
                r.SubmissionId,
                r.TestCaseId,
                r.TestCase.IsSample,
                r.TestCase.OrderIndex,
                r.Status,
                r.ExecutionTimeMs,
                r.MemoryUsedKb,
                r.TestCase.Input,
                r.TestCase.ExpectedOutput,
                r.ActualOutput,
                r.Stderr))
            .ToListAsync(ct);

        return new AdminSubmissionDetailDto(
            new AdminSubmissionCoreDto(
                submission.Id,
                submission.Code,
                submission.UserId,
                submission.ProblemId,
                submission.LanguageId,
                submission.SourceCode,
                submission.Status,
                submission.ExecutionTimeMs,
                submission.MemoryUsedKb,
                submission.CompileOutput,
                submission.ErrorMessage,
                submission.IsOvertime,
                submission.SubmittedAt,
                submission.JudgedAt),
            user?.FullName ?? "Người dùng",
            user?.Email ?? "—",
            submission.Problem.Code,
            submission.Problem.Title,
            submission.Language.Name,
            testResults);
    }

    private async Task<IReadOnlyList<Guid>> ResolveProblemLanguageIdsAsync(
        Guid categoryId,
        IReadOnlyList<Guid>? requestedIds,
        CancellationToken ct)
    {
        List<Guid> resolved;
        if (requestedIds is { Count: > 0 })
        {
            resolved = requestedIds.Distinct().ToList();
        }
        else
        {
            // Kế thừa danh sách ngôn ngữ mặc định theo danh mục khi không chỉ định riêng (BR-16).
            resolved = await db.CategoryLanguages
                .AsNoTracking()
                .Where(cl => cl.CategoryId == categoryId && cl.Language.IsActive)
                .Select(cl => cl.LanguageId)
                .ToListAsync(ct);
        }

        if (resolved.Count == 0)
        {
            return [];
        }

        var validCount = await db.ProgrammingLanguages
            .AsNoTracking()
            .CountAsync(l => resolved.Contains(l.Id), ct);

        if (validCount != resolved.Count)
        {
            throw new AppException("Danh sách ngôn ngữ lập trình chứa ID không hợp lệ.", 400, "VALIDATION_ERROR");
        }

        return resolved;
    }

    private async Task SyncProblemLanguagesAsync(
        Guid problemId,
        IReadOnlyList<Guid> languageIds,
        Dictionary<Guid, string?>? starterCodes,
        CancellationToken ct)
    {
        var existing = await db.ProblemLanguages
            .Where(pl => pl.ProblemId == problemId)
            .ToListAsync(ct);

        if (existing.Count > 0)
        {
            db.ProblemLanguages.RemoveRange(existing);
        }

        foreach (var langId in languageIds)
        {
            string? starter = null;
            if (starterCodes is not null && starterCodes.TryGetValue(langId, out var code))
            {
                starter = string.IsNullOrWhiteSpace(code) ? null : code;
            }

            db.ProblemLanguages.Add(new ProblemLanguage
            {
                ProblemId = problemId,
                LanguageId = langId,
                StarterCode = starter
            });
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task<string> GenerateNextProblemCodeAsync(CancellationToken ct)
    {
        var existingCodes = await db.Problems
            .AsNoTracking()
            .Where(p => p.Code.StartsWith("CL-"))
            .Select(p => p.Code)
            .ToListAsync(ct);

        var maxNumber = 0;
        foreach (var code in existingCodes)
        {
            if (code.Length > 3 && int.TryParse(code[3..], out var num) && num > maxNumber)
            {
                maxNumber = num;
            }
        }

        return $"CL-{(maxNumber + 1):D3}";
    }

    private async Task<AdminProblemDto> BuildAdminProblemDtoAsync(Guid problemId, CancellationToken ct)
    {
        var problem = await db.Problems.AsNoTracking().FirstAsync(p => p.Id == problemId, ct);
        var categoryName = await db.GetCategoryNameAsync(problem.CategoryId, ct) ?? "—";
        var langIds = await db.ProblemLanguages
            .AsNoTracking()
            .Where(pl => pl.ProblemId == problemId)
            .Select(pl => pl.LanguageId)
            .ToListAsync(ct);
        var tcCount = await db.TestCases.AsNoTracking().CountAsync(tc => tc.ProblemId == problemId, ct);
        var subCount = await db.Submissions.AsNoTracking().CountAsync(s => s.ProblemId == problemId, ct);

        return new AdminProblemDto(
            problem.Id,
            problem.CategoryId,
            categoryName,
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
            langIds,
            langIds.Count,
            tcCount,
            subCount,
            problem.Scope);
    }
}
