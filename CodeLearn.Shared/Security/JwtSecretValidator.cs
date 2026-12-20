using System.Text;

namespace CodeLearn.Shared.Security;

public static class JwtSecretValidator
{
    public const int MinimumSecretBytes = 32;

    private static readonly string[] ForbiddenPlaceholders =
    [
        "CHANGE_ME",
        "YOUR_SECRET",
        "REPLACE_WITH",
        "DEFAULT_SECRET",
        "PLACEHOLDER"
    ];

    /// <summary>
    /// Rejects missing, short, or placeholder JWT signing keys at startup.
    /// </summary>
    public static string Validate(string? secretKey)
    {
        if (string.IsNullOrWhiteSpace(secretKey))
        {
            throw new InvalidOperationException("Thiếu cấu hình Jwt:SecretKey.");
        }

        var trimmed = secretKey.Trim();
        if (Encoding.UTF8.GetByteCount(trimmed) < MinimumSecretBytes)
        {
            throw new InvalidOperationException(
                $"Jwt:SecretKey phải có độ dài tối thiểu {MinimumSecretBytes} bytes.");
        }

        if (ForbiddenPlaceholders.Any(p => trimmed.Contains(p, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(
                "Jwt:SecretKey đang sử dụng giá trị mẫu không an toàn. Vui lòng cấu hình khóa bí mật thực tế.");
        }

        return trimmed;
    }
}
