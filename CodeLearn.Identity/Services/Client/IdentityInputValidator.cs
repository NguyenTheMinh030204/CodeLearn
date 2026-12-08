using System.Net.Mail;
using System.Text.RegularExpressions;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Identity.Services.Client;

internal static partial class IdentityInputValidator
{
    internal const int MinFullNameLength = 2;
    internal const int MaxFullNameLength = 100;
    internal const int MaxEmailLength = 254;
    internal const int MaxEmailLocalPartLength = 64;
    internal const int MinPasswordLength = 8;
    internal const int MaxPasswordLength = 128;
    internal const int MaxRawPhoneLength = 30;

    public static string NormalizeAndValidateFullName(string? rawFullName)
    {
        if (string.IsNullOrWhiteSpace(rawFullName))
        {
            throw new AppException("Họ tên không được để trống.", 400, "VALIDATION_ERROR");
        }

        var fullName = rawFullName.Trim();
        if (fullName.Length < MinFullNameLength)
        {
            throw new AppException($"Họ tên phải có ít nhất {MinFullNameLength} ký tự.", 400, "VALIDATION_ERROR");
        }

        if (fullName.Length > MaxFullNameLength)
        {
            throw new AppException($"Họ tên không được vượt quá {MaxFullNameLength} ký tự.", 400, "VALIDATION_ERROR");
        }

        if (!FullNameRegex().IsMatch(fullName))
        {
            throw new AppException(
                "Họ tên chỉ được chứa chữ cái, khoảng trắng, dấu gạch nối (-) hoặc dấu nháy đơn (').",
                400,
                "VALIDATION_ERROR");
        }

        return fullName;
    }

    public static string NormalizeAndValidateEmail(string? rawEmail)
    {
        if (string.IsNullOrWhiteSpace(rawEmail))
        {
            throw new AppException("Email không được để trống.", 400, "VALIDATION_ERROR");
        }

        var email = rawEmail.Trim().ToLowerInvariant();
        if (email.Length > MaxEmailLength)
        {
            throw new AppException($"Email không được vượt quá {MaxEmailLength} ký tự.", 400, "VALIDATION_ERROR");
        }

        if (email.Any(char.IsWhiteSpace))
        {
            throw new AppException("Email không được chứa khoảng trắng.", 400, "VALIDATION_ERROR");
        }

        var atIndex = email.IndexOf('@');
        if (atIndex <= 0 || atIndex != email.LastIndexOf('@'))
        {
            throw new AppException("Định dạng email không hợp lệ.", 400, "VALIDATION_ERROR");
        }

        var localPart = email[..atIndex];
        var domainPart = email[(atIndex + 1)..];
        if (localPart.Length > MaxEmailLocalPartLength)
        {
            throw new AppException(
                $"Phần tên email trước @ không được vượt quá {MaxEmailLocalPartLength} ký tự.",
                400,
                "VALIDATION_ERROR");
        }

        if (!domainPart.Contains('.') ||
            domainPart.StartsWith('.') ||
            domainPart.EndsWith('.') ||
            !MailAddress.TryCreate(email, out var parsed) ||
            !string.Equals(parsed.Address, email, StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException("Định dạng email không hợp lệ.", 400, "VALIDATION_ERROR");
        }

        return email;
    }

    public static string? NormalizeAndValidatePhoneNumber(string? rawPhoneNumber)
    {
        if (string.IsNullOrWhiteSpace(rawPhoneNumber))
        {
            return null;
        }

        var trimmed = rawPhoneNumber.Trim();
        if (trimmed.Length > MaxRawPhoneLength)
        {
            throw new AppException("Số điện thoại không hợp lệ.", 400, "VALIDATION_ERROR");
        }

        var stripped = PhoneFormattingRegex().Replace(trimmed, string.Empty);
        if (!VietnamesePhoneRegex().IsMatch(stripped))
        {
            throw new AppException(
                "Số điện thoại không hợp lệ (ví dụ: 0987654321 hoặc +84987654321).",
                400,
                "VALIDATION_ERROR");
        }

        // Normalize +84xxxxxxxxx to domestic 0xxxxxxxxx format for consistent storage.
        return stripped.StartsWith("+84", StringComparison.Ordinal) ? $"0{stripped[3..]}" : stripped;
    }

    public static void ValidateNewPassword(string? password, string fieldLabel)
    {
        if (string.IsNullOrEmpty(password))
        {
            throw new AppException($"{fieldLabel} không được để trống.", 400, "VALIDATION_ERROR");
        }

        if (password.Length < MinPasswordLength)
        {
            throw new AppException($"{fieldLabel} phải có ít nhất {MinPasswordLength} ký tự.", 400, "VALIDATION_ERROR");
        }

        if (password.Length > MaxPasswordLength)
        {
            throw new AppException($"{fieldLabel} không được vượt quá {MaxPasswordLength} ký tự.", 400, "VALIDATION_ERROR");
        }

        if (password.Any(char.IsWhiteSpace))
        {
            throw new AppException($"{fieldLabel} không được chứa khoảng trắng.", 400, "VALIDATION_ERROR");
        }

        if (!password.Any(char.IsUpper) || !password.Any(char.IsLower) || !password.Any(char.IsDigit))
        {
            throw new AppException(
                $"{fieldLabel} phải có ít nhất 1 chữ hoa, 1 chữ thường và 1 chữ số.",
                400,
                "VALIDATION_ERROR");
        }
    }

    [GeneratedRegex(@"^[\p{L}]+(?:[ '\-][\p{L}]+)*$")]
    private static partial Regex FullNameRegex();

    [GeneratedRegex(@"[\s().-]+")]
    private static partial Regex PhoneFormattingRegex();

    [GeneratedRegex(@"^(0\d{9}|\+84\d{9})$")]
    private static partial Regex VietnamesePhoneRegex();
}
