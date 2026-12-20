using CodeLearn.Shared.Security;

namespace CodeLearn.UnitTests.Shared;

public sealed class JwtSecretValidatorTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("short-secret-key")]
    [InlineData("CHANGE_ME_TO_A_SECURE_32_CHAR_SECRET_KEY")]
    [InlineData("REPLACE_WITH_AT_LEAST_32_CHARS_RANDOM_SECRET")]
    [InlineData("my_your_secret_value_with_more_than_32_chars")]
    public void Validate_WeakOrPlaceholderSecret_ThrowsInvalidOperationException(string? invalidSecret)
    {
        Assert.Throws<InvalidOperationException>(() => JwtSecretValidator.Validate(invalidSecret));
    }

    [Fact]
    public void Validate_Strong32ByteSecret_ReturnsTrimmedSecret()
    {
        const string strongSecret = "  k9#Qp2$Lm8!Vz4@Nx7^Rt1&Yw6*Bc3%Df5  ";

        var validated = JwtSecretValidator.Validate(strongSecret);

        Assert.Equal(strongSecret.Trim(), validated);
    }
}
