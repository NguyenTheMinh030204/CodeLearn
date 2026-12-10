using System.Text.RegularExpressions;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Learning.Services.Admin;

internal static partial class LearningInputValidator
{
    private const int MaxCategoryNameLength = 150;
    private const int MaxCategoryCodeLength = 30;
    private const int MaxCourseCodeLength = 30;
    private const int MaxLevelLength = 30;
    private const int MaxTitleLength = 255;
    private const int MaxSlugLength = 255;
    private const int MaxDescriptionLength = 2000;
    private const int MaxUrlLength = 2048;
    private const int MaxDurationMinutes = 600;
    private const long MaxResourceSizeBytes = 100L * 1024 * 1024;

    private static readonly string[] StandardLevels = ["Beginner", "Intermediate", "Advanced"];

    private static readonly HashSet<string> AllowedResourceTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "File",
        "Link",
        "Slide",
        "SourceCode"
    };

    public static string ValidateRequiredText(string? value, string fieldLabel, int maxLength = MaxTitleLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new AppException($"{fieldLabel} không được để trống.", 400, "VALIDATION_ERROR");
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new AppException($"{fieldLabel} không được vượt quá {maxLength} ký tự.", 400, "VALIDATION_ERROR");
        }

        return trimmed;
    }

    public static string? ValidateOptionalDescription(string? value, string fieldLabel = "Mô tả", int maxLength = MaxDescriptionLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new AppException($"{fieldLabel} không được vượt quá {maxLength} ký tự.", 400, "VALIDATION_ERROR");
        }

        return trimmed;
    }

    public static string ValidateCategoryName(string? value)
        => ValidateRequiredText(value, "Tên danh mục", MaxCategoryNameLength);

    public static string ValidateCategoryCode(string? value)
    {
        var trimmed = ValidateRequiredText(value, "Mã danh mục", MaxCategoryCodeLength).ToUpperInvariant();
        if (!CourseCodeRegex().IsMatch(trimmed))
        {
            throw new AppException(
                "Mã danh mục chỉ được chứa chữ cái, chữ số, dấu gạch ngang (-) hoặc gạch dưới (_).",
                400,
                "VALIDATION_ERROR");
        }

        return trimmed;
    }

    public static string ValidateCourseCode(string? value)
    {
        var trimmed = ValidateRequiredText(value, "Mã khóa học", MaxCourseCodeLength).ToUpperInvariant();
        if (!CourseCodeRegex().IsMatch(trimmed))
        {
            throw new AppException(
                "Mã khóa học chỉ được chứa chữ cái, chữ số, dấu gạch ngang (-) hoặc gạch dưới (_).",
                400,
                "VALIDATION_ERROR");
        }

        return trimmed;
    }

    public static string ValidateSlug(string? value)
    {
        var normalized = ValidateRequiredText(value, "Slug", MaxSlugLength).ToLowerInvariant();
        if (!SlugRegex().IsMatch(normalized))
        {
            throw new AppException(
                "Slug chỉ được chứa chữ thường không dấu, chữ số và dấu gạch ngang (-).",
                400,
                "VALIDATION_ERROR");
        }

        return normalized;
    }

    public static string ValidateCourseLevel(string? value)
    {
        var trimmed = ValidateRequiredText(value, "Trình độ khóa học", MaxLevelLength);
        if (trimmed.Length < 2)
        {
            throw new AppException("Trình độ khóa học phải có ít nhất 2 ký tự.", 400, "VALIDATION_ERROR");
        }

        // Preserve canonical casing for common levels while allowing custom extensible levels.
        var standard = StandardLevels.FirstOrDefault(l => string.Equals(l, trimmed, StringComparison.OrdinalIgnoreCase));
        return standard ?? trimmed;
    }

    public static string? ValidateOptionalCourseLevel(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : ValidateCourseLevel(value);

    public static string ValidateResourceType(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new AppException("Loại tài liệu không được để trống.", 400, "VALIDATION_ERROR");
        }

        var trimmed = value.Trim();
        var matched = AllowedResourceTypes.FirstOrDefault(t => string.Equals(t, trimmed, StringComparison.OrdinalIgnoreCase));
        if (matched is null)
        {
            throw new AppException(
                "Loại tài liệu chỉ chấp nhận: File, Link, Slide hoặc SourceCode.",
                400,
                "VALIDATION_ERROR");
        }

        return matched;
    }

    public static string? ValidateOptionalHttpUrl(string? value, string fieldLabel)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return ValidateRequiredHttpUrl(value, fieldLabel);
    }

    public static string ValidateRequiredHttpUrl(string? value, string fieldLabel)
    {
        var trimmed = ValidateRequiredText(value, fieldLabel, MaxUrlLength);
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new AppException($"{fieldLabel} phải là đường dẫn HTTP/HTTPS hợp lệ.", 400, "VALIDATION_ERROR");
        }

        return trimmed;
    }

    public static int ValidatePositiveOrder(int value, string fieldLabel = "Thứ tự hiển thị")
    {
        if (value < 1)
        {
            throw new AppException($"{fieldLabel} phải là số nguyên lớn hơn hoặc bằng 1.", 400, "VALIDATION_ERROR");
        }

        return value;
    }

    public static int ValidateNonNegativeOrder(int value, string fieldLabel = "Thứ tự hiển thị")
    {
        if (value < 0)
        {
            throw new AppException($"{fieldLabel} không được nhỏ hơn 0.", 400, "VALIDATION_ERROR");
        }

        return value;
    }

    public static int? ValidateOptionalDuration(int? value)
    {
        if (!value.HasValue)
        {
            return null;
        }

        if (value.Value < 1 || value.Value > MaxDurationMinutes)
        {
            throw new AppException(
                $"Thời lượng bài học phải nằm trong khoảng 1 đến {MaxDurationMinutes} phút.",
                400,
                "VALIDATION_ERROR");
        }

        return value.Value;
    }

    public static long? ValidateOptionalFileSize(long? value)
    {
        if (!value.HasValue)
        {
            return null;
        }

        if (value.Value < 0 || value.Value > MaxResourceSizeBytes)
        {
            throw new AppException(
                "Dung lượng tệp phải không âm và không vượt quá 100MB.",
                400,
                "VALIDATION_ERROR");
        }

        return value.Value;
    }

    public static void ValidatePagination(int page, int pageSize, int maxPageSize = 100)
    {
        if (page < 1)
        {
            throw new AppException("Tham số page phải lớn hơn hoặc bằng 1.", 400, "VALIDATION_ERROR");
        }

        if (pageSize < 1 || pageSize > maxPageSize)
        {
            throw new AppException($"Tham số pageSize phải nằm trong khoảng 1 đến {maxPageSize}.", 400, "VALIDATION_ERROR");
        }
    }

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9_-]*$")]
    private static partial Regex CourseCodeRegex();

    [GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex SlugRegex();
}
