using CodeLearn.Identity.Services.Client;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.UnitTests.Identity;

public sealed class IdentityInputValidatorTests
{
    [Theory]
    [InlineData("  Nguyễn Văn An  ", "Nguyễn Văn An")]
    [InlineData("O'Brien-Smith", "O'Brien-Smith")]
    [InlineData("Lê Thị Đan", "Lê Thị Đan")]
    public void NormalizeAndValidateFullName_ValidInput_ReturnsTrimmedName(string raw, string expected)
    {
        var result = IdentityInputValidator.NormalizeAndValidateFullName(raw);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("A")]
    [InlineData("Nguyen Van 123")]
    [InlineData("Nguyen@An")]
    public void NormalizeAndValidateFullName_InvalidInput_ThrowsValidationError(string? raw)
    {
        var ex = Assert.Throws<AppException>(() => IdentityInputValidator.NormalizeAndValidateFullName(raw));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("VALIDATION_ERROR", ex.ErrorCode);
    }

    [Theory]
    [InlineData("  User.Name@Example.COM ", "user.name@example.com")]
    [InlineData("dev+tag@codelearn.vn", "dev+tag@codelearn.vn")]
    public void NormalizeAndValidateEmail_ValidInput_ReturnsNormalizedLowercase(string raw, string expected)
    {
        var result = IdentityInputValidator.NormalizeAndValidateEmail(raw);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-email")]
    [InlineData("user@localhost")]
    [InlineData("user@.example.com")]
    [InlineData("user name@example.com")]
    public void NormalizeAndValidateEmail_InvalidInput_ThrowsValidationError(string? raw)
    {
        var ex = Assert.Throws<AppException>(() => IdentityInputValidator.NormalizeAndValidateEmail(raw));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("VALIDATION_ERROR", ex.ErrorCode);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData("0987 654 321", "0987654321")]
    [InlineData("+84 (987) 654-321", "0987654321")]
    public void NormalizeAndValidatePhoneNumber_ValidOrEmpty_NormalizesCorrectly(string? raw, string? expected)
    {
        var result = IdentityInputValidator.NormalizeAndValidatePhoneNumber(raw);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("+1987654321")]
    [InlineData("09876543210")]
    public void NormalizeAndValidatePhoneNumber_InvalidInput_ThrowsValidationError(string raw)
    {
        var ex = Assert.Throws<AppException>(() => IdentityInputValidator.NormalizeAndValidatePhoneNumber(raw));
        Assert.Equal(400, ex.StatusCode);
    }

    [Fact]
    public void ValidateNewPassword_StrongPassword_DoesNotThrow()
    {
        var ex = Record.Exception(() => IdentityInputValidator.ValidateNewPassword("StrongPass1", "Mật khẩu"));
        Assert.Null(ex);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Short1A")]
    [InlineData("alllowercase1")]
    [InlineData("ALLUPPERCASE1")]
    [InlineData("NoDigitsHere")]
    [InlineData("Has Space1A")]
    public void ValidateNewPassword_WeakPassword_ThrowsValidationError(string? password)
    {
        var ex = Assert.Throws<AppException>(() => IdentityInputValidator.ValidateNewPassword(password, "Mật khẩu"));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("VALIDATION_ERROR", ex.ErrorCode);
    }
}
