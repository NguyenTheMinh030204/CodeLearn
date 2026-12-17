using System.Globalization;
using System.Text;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Learning.Services;

internal sealed record ParsedCourseSearch(
    string NormalizedPhrase,
    IReadOnlyList<string> Tokens);

internal static class CourseSearchHelper
{
    public const int MaxSearchLength = 120;
    private const int MaxTokens = 8;

    public static ParsedCourseSearch? Parse(string? rawSearch)
    {
        if (string.IsNullOrWhiteSpace(rawSearch))
        {
            return null;
        }

        var trimmed = rawSearch.Trim();
        if (trimmed.Length > MaxSearchLength)
        {
            throw new AppException(
                $"Từ khóa tìm kiếm không được vượt quá {MaxSearchLength} ký tự.",
                400,
                "VALIDATION_ERROR");
        }

        var rawTokens = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (rawTokens.Length == 0)
        {
            return null;
        }

        var normalizedPhrase = Normalize(string.Join(' ', rawTokens));
        var tokens = rawTokens
            .Select(Normalize)
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .Take(MaxTokens)
            .ToArray();

        if (tokens.Length == 0)
        {
            return null;
        }

        return new ParsedCourseSearch(normalizedPhrase, tokens);
    }

    public static bool TryComputeRelevanceRank(
        ParsedCourseSearch search,
        string code,
        string title,
        string slug,
        string categoryName,
        string? description,
        out int rank)
    {
        var normCode = Normalize(code);
        var normTitle = Normalize(title);
        var normSlug = Normalize(slug);
        var normCategory = Normalize(categoryName);
        var normDesc = string.IsNullOrEmpty(description) ? string.Empty : Normalize(description);

        foreach (var token in search.Tokens)
        {
            var matched =
                normTitle.Contains(token, StringComparison.Ordinal) ||
                normCode.Contains(token, StringComparison.Ordinal) ||
                normSlug.Contains(token, StringComparison.Ordinal) ||
                normCategory.Contains(token, StringComparison.Ordinal) ||
                normDesc.Contains(token, StringComparison.Ordinal);

            if (!matched)
            {
                rank = int.MaxValue;
                return false;
            }
        }

        var phrase = search.NormalizedPhrase;
        if (normCode == phrase)
        {
            rank = 0;
        }
        else if (normTitle == phrase)
        {
            rank = 1;
        }
        else if (normCode.StartsWith(phrase, StringComparison.Ordinal) ||
                 normTitle.StartsWith(phrase, StringComparison.Ordinal))
        {
            rank = 2;
        }
        else if (normTitle.Contains(phrase, StringComparison.Ordinal) ||
                 normCode.Contains(phrase, StringComparison.Ordinal))
        {
            rank = 3;
        }
        else if (search.Tokens.All(t => normTitle.Contains(t, StringComparison.Ordinal)))
        {
            rank = 4;
        }
        else if (normCategory.Contains(phrase, StringComparison.Ordinal) ||
                 normSlug.Contains(phrase, StringComparison.Ordinal))
        {
            rank = 5;
        }
        else
        {
            rank = 6;
        }

        return true;
    }

    // Strips Vietnamese diacritics (including đ/Đ) and lowercases for accent-insensitive matching.
    private static string Normalize(string input)
    {
        var decomposed = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);

        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            sb.Append(ch switch
            {
                'đ' or 'Đ' => 'd',
                _ => char.ToLowerInvariant(ch)
            });
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
