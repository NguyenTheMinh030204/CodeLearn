using System.Text;
using System.Text.RegularExpressions;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Judge.Services.Admin;

public static partial class JudgeInputValidator
{
    public static readonly HashSet<string> AllowedDifficulties = new(StringComparer.OrdinalIgnoreCase)
    {
        "Easy",
        "Medium",
        "Hard"
    };

    public static readonly HashSet<string> AllowedProblemTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Algorithm",
        "DatabaseSQL",
        "ShellScript",
        "FrontendLogic",
        "FrontendUI",
        "OOP",
        "DebugFix",
        "ApiBackend"
    };

    public static string NormalizeDifficulty(string? difficulty)
    {
        var trimmed = (difficulty ?? string.Empty).Trim();
        var match = AllowedDifficulties.FirstOrDefault(d => string.Equals(d, trimmed, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            throw new AppException("Độ khó bài tập phải là Easy, Medium hoặc Hard.", 400, "VALIDATION_ERROR");
        }
        return match;
    }

    public static string NormalizeProblemType(string? problemType)
    {
        var trimmed = string.IsNullOrWhiteSpace(problemType) ? "Algorithm" : problemType.Trim();
        var match = AllowedProblemTypes.FirstOrDefault(t => string.Equals(t, trimmed, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            throw new AppException(
                "Loại bài tập không hợp lệ.",
                400,
                "VALIDATION_ERROR");
        }
        return match;
    }

    public static string GenerateSlug(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var normalized = input.Trim().ToLowerInvariant()
            .Replace('đ', 'd')
            .Normalize(NormalizationForm.FormD);

        var sb = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) !=
                System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                sb.Append(ch);
            }
        }

        var ascii = sb.ToString().Normalize(NormalizationForm.FormC);
        var slug = NonAlphaNumRegex().Replace(ascii, "-").Trim('-');
        return slug.Length > 255 ? slug[..255].TrimEnd('-') : slug;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphaNumRegex();
}
