using System.Text;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Storage;

namespace CodeLearn.UnitTests.Shared;

public sealed class StorageSecurityTests
{
    private static readonly byte[] ValidPngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
    private static readonly byte[] ValidJpegBytes = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];
    private static readonly byte[] ValidWebpBytes = [0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50];

    [Fact]
    public async Task ImageUploadValidator_ValidPng_ReturnsCanonicalMimeAndResetsStreamPosition()
    {
        using var stream = new MemoryStream(ValidPngBytes);

        var result = await ImageUploadValidator.ValidateAsync(stream, "avatar.PNG", ValidPngBytes.Length, 2 * 1024 * 1024, "Too large");

        Assert.Equal(".png", result.Extension);
        Assert.Equal("image/png", result.CanonicalContentType);
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public async Task ImageUploadValidator_ValidJpegAndWebp_Succeed()
    {
        using var jpeg = new MemoryStream(ValidJpegBytes);
        using var webp = new MemoryStream(ValidWebpBytes);

        var jpegResult = await ImageUploadValidator.ValidateAsync(jpeg, "photo.jpeg", ValidJpegBytes.Length, 1024, "Too large");
        var webpResult = await ImageUploadValidator.ValidateAsync(webp, "banner.webp", ValidWebpBytes.Length, 1024, "Too large");

        Assert.Equal("image/jpeg", jpegResult.CanonicalContentType);
        Assert.Equal("image/webp", webpResult.CanonicalContentType);
    }

    [Fact]
    public async Task ImageUploadValidator_DisguisedHtmlAsPng_ThrowsInvalidFileType()
    {
        var htmlBytes = Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>");
        using var stream = new MemoryStream(htmlBytes);

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            ImageUploadValidator.ValidateAsync(stream, "evil.png", htmlBytes.Length, 1024, "Too large"));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("INVALID_FILE_TYPE", ex.ErrorCode);
    }

    [Fact]
    public async Task ImageUploadValidator_OversizedFile_ThrowsInvalidFileSize()
    {
        using var stream = new MemoryStream(ValidPngBytes);

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            ImageUploadValidator.ValidateAsync(stream, "big.png", 3 * 1024 * 1024, 2 * 1024 * 1024, "Too large"));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("INVALID_FILE_SIZE", ex.ErrorCode);
    }

    [Fact]
    public void StorageUrlHelper_OwnedAvatarUrl_ExtractsObjectName()
    {
        var userId = Guid.NewGuid();
        var prefix = $"avatars/{userId:N}-";
        var url = $"http://localhost:9000/codelearn-media/{prefix}1700000000.png";

        var ok = StorageUrlHelper.TryExtractOwnedObjectName(
            url, "codelearn-media", "localhost:9000", null, prefix, out var objectName);

        Assert.True(ok);
        Assert.Equal($"{prefix}1700000000.png", objectName);
    }

    [Theory]
    [InlineData("http://evil.example.com/codelearn-media/avatars/owner-1.png", "avatars/owner-")]
    [InlineData("http://localhost:9999/codelearn-media/avatars/owner-1.png", "avatars/owner-")]
    [InlineData("http://localhost:9000/codelearn-media/avatars/other-user-1.png", "avatars/owner-")]
    [InlineData("http://localhost:9000/codelearn-media/thumbnails/course-1.png", "avatars/owner-")]
    [InlineData("http://localhost:9000/codelearn-media/avatars/owner-..%2Fsecret.png", "avatars/owner-")]
    [InlineData("http://localhost:9000/other-bucket/avatars/owner-1.png", "avatars/owner-")]
    [InlineData("javascript:alert(1)", "avatars/owner-")]
    public void StorageUrlHelper_UntrustedOrCrossOwnerUrl_ReturnsFalse(string url, string requiredPrefix)
    {
        var ok = StorageUrlHelper.TryExtractOwnedObjectName(
            url, "codelearn-media", "localhost:9000", null, requiredPrefix, out var objectName);

        Assert.False(ok);
        Assert.Equal(string.Empty, objectName);
    }

    [Fact]
    public void StorageUrlHelper_MatchesConfiguredPublicBaseUrl()
    {
        var ok = StorageUrlHelper.TryExtractOwnedObjectName(
            "https://cdn.codelearn.vn/codelearn-media/badges/first_solve-1.png",
            "codelearn-media",
            "minio:9000",
            "https://cdn.codelearn.vn",
            "badges/first_solve-",
            out var objectName);

        Assert.True(ok);
        Assert.Equal("badges/first_solve-1.png", objectName);
    }
}
