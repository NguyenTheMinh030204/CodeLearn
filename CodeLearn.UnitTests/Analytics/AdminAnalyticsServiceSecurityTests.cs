using System.Text;
using CodeLearn.Analytics.Data;
using CodeLearn.Analytics.DTOs.Admin;
using CodeLearn.Analytics.Entities;
using CodeLearn.Analytics.Services.Admin;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Storage;
using CodeLearn.UnitTests.TestHelpers;
using NSubstitute;

namespace CodeLearn.UnitTests.Analytics;

public sealed class AdminAnalyticsServiceSecurityTests
{
    private static readonly byte[] ValidPngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];

    private readonly IAnalyticsDbContext _db = Substitute.For<IAnalyticsDbContext>();
    private readonly IStorageService _storage = Substitute.For<IStorageService>();
    private readonly AdminAnalyticsService _sut;

    public AdminAnalyticsServiceSecurityTests()
    {
        _sut = new AdminAnalyticsService(_db, _storage);
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("BADGE/TRAVERSAL")]
    [InlineData("BADGE\\WIN")]
    [InlineData("BADGE$1")]
    public async Task CreateBadgeAsync_InvalidCodeCharacters_ThrowsValidationError(string invalidCode)
    {
        var badges = MockDbSetFactory.Create<Badge>();
        _db.Badges.Returns(badges);
        var req = new UpsertBadgeRequest(invalidCode, "Badge Name", "Desc", null, "SolvedCount", 1);

        var ex = await Assert.ThrowsAsync<AppException>(() => _sut.CreateBadgeAsync(req));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("VALIDATION_ERROR", ex.ErrorCode);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("ftp://example.com/icon.png")]
    public async Task CreateBadgeAsync_NonHttpIconUrl_ThrowsValidationError(string badIconUrl)
    {
        var badges = MockDbSetFactory.Create<Badge>();
        _db.Badges.Returns(badges);
        var req = new UpsertBadgeRequest("FIRST_SOLVE", "First Solve", "Desc", badIconUrl, "SolvedCount", 1);

        var ex = await Assert.ThrowsAsync<AppException>(() => _sut.CreateBadgeAsync(req));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("VALIDATION_ERROR", ex.ErrorCode);
    }

    [Fact]
    public async Task UploadBadgeIconAsync_DisguisedHtmlFile_ThrowsValidationErrorAndDoesNotUpload()
    {
        var badge = new Badge
        {
            Id = Guid.NewGuid(),
            Code = "FIRST_SOLVE",
            Name = "First Solve",
            Description = "Desc",
            CriteriaType = "SolvedCount",
            CriteriaThreshold = 1
        };
        var badges = MockDbSetFactory.Create(badge);
        _db.Badges.Returns(badges);

        var html = Encoding.UTF8.GetBytes("<svg onload=alert(1)></svg>");
        using var stream = new MemoryStream(html);

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            _sut.UploadBadgeIconAsync(badge.Id, stream, "evil.png", "image/svg+xml", html.Length));

        Assert.Equal(400, ex.StatusCode);
        await _storage.DidNotReceive().UploadFileAsync(
            Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UploadBadgeIconAsync_ValidPngWithSpoofedClientMime_UploadsCanonicalImagePng()
    {
        var badge = new Badge
        {
            Id = Guid.NewGuid(),
            Code = "FIRST_SOLVE",
            Name = "First Solve",
            Description = "Desc",
            IconUrl = "http://localhost:9000/codelearn-media/badges/first_solve-100.png",
            CriteriaType = "SolvedCount",
            CriteriaThreshold = 1
        };
        var badges = MockDbSetFactory.Create(badge);
        _db.Badges.Returns(badges);
        var userBadges = MockDbSetFactory.Create<UserBadge>();
        _db.UserBadges.Returns(userBadges);

        const string newUrl = "http://localhost:9000/codelearn-media/badges/first_solve-200.png";
        _storage.UploadFileAsync(
                Arg.Any<Stream>(),
                Arg.Is<string>(k => k.StartsWith("badges/first_solve-", StringComparison.Ordinal) && k.EndsWith(".png", StringComparison.Ordinal)),
                "image/png",
                ValidPngBytes.Length,
                Arg.Any<CancellationToken>())
            .Returns(newUrl);

        using var stream = new MemoryStream(ValidPngBytes);
        var result = await _sut.UploadBadgeIconAsync(badge.Id, stream, "icon.png", "text/html", ValidPngBytes.Length);

        Assert.Equal(newUrl, result.IconUrl);
        await _storage.Received(1).DeleteFileByUrlAsync(
            "http://localhost:9000/codelearn-media/badges/first_solve-100.png",
            "badges/first_solve-",
            Arg.Any<CancellationToken>());
    }
}
