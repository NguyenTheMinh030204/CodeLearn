using CodeLearn.Identity.Data;
using CodeLearn.Identity.DTOs.Client;
using CodeLearn.Identity.Entities;
using CodeLearn.Identity.Services.Client;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Notifications;
using CodeLearn.Shared.Storage;
using CodeLearn.UnitTests.TestHelpers;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using NSubstitute;

namespace CodeLearn.UnitTests.Identity;

public sealed class ProfileServiceSecurityTests
{
    private static readonly byte[] ValidPngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];

    private readonly IIdentityDbContext _db = Substitute.For<IIdentityDbContext>();
    private readonly IPasswordHasher<User> _passwordHasher = Substitute.For<IPasswordHasher<User>>();
    private readonly IStorageService _storage = Substitute.For<IStorageService>();
    private readonly ITokenService _tokenService = Substitute.For<ITokenService>();
    private readonly IRedisCacheService _redis = Substitute.For<IRedisCacheService>();
    private readonly IConfiguration _configuration = new ConfigurationBuilder().Build();
    private readonly INotificationDispatcher _notifications = Substitute.For<INotificationDispatcher>();
    private readonly ProfileService _sut;

    public ProfileServiceSecurityTests()
    {
        _sut = new ProfileService(_db, _passwordHasher, _storage, _tokenService, _redis, _configuration, _notifications);
    }

    [Fact]
    public async Task UpdateMeAsync_ArbitraryAvatarUrl_ThrowsValidationError()
    {
        var user = CreateUser("http://localhost:9000/codelearn-media/avatars/old.png");
        var users = MockDbSetFactory.Create(user);
        _db.Users.Returns(users);

        var request = new UpdateProfileRequest(
            "Nguyen Van A",
            null,
            "Male",
            null,
            null,
            "http://localhost:9000/codelearn-media/thumbnails/victim-course.png");

        var ex = await Assert.ThrowsAsync<AppException>(() => _sut.UpdateMeAsync(user.Id, request));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("VALIDATION_ERROR", ex.ErrorCode);
        await _db.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateMeAsync_EmptyAvatarUrl_ClearsAvatar()
    {
        var user = CreateUser("http://localhost:9000/codelearn-media/avatars/old.png");
        var users = MockDbSetFactory.Create(user);
        _db.Users.Returns(users);

        var request = new UpdateProfileRequest("Nguyen Van A", null, "Male", null, "Bio", "");

        var result = await _sut.UpdateMeAsync(user.Id, request);

        Assert.Null(result.AvatarUrl);
        Assert.Null(user.AvatarUrl);
        await _db.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateMeAsync_UnchangedCurrentAvatarUrl_Succeeds()
    {
        const string currentUrl = "http://localhost:9000/codelearn-media/avatars/current.png";
        var user = CreateUser(currentUrl);
        var users = MockDbSetFactory.Create(user);
        _db.Users.Returns(users);

        var request = new UpdateProfileRequest("Nguyen Van B", null, "Female", null, "Updated bio", currentUrl);

        var result = await _sut.UpdateMeAsync(user.Id, request);

        Assert.Equal(currentUrl, result.AvatarUrl);
        Assert.Equal("Nguyen Van B", user.FullName);
        await _db.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UploadAvatarAsync_DeletesOldAvatarUsingUserOwnedPrefixAndCanonicalMime()
    {
        var user = CreateUser("http://localhost:9000/codelearn-media/avatars/victim.png");
        var users = MockDbSetFactory.Create(user);
        _db.Users.Returns(users);
        var expectedPrefix = $"avatars/{user.Id:N}-";
        var newUrl = $"http://localhost:9000/codelearn-media/{expectedPrefix}999.png";

        _storage.UploadFileAsync(
                Arg.Any<Stream>(),
                Arg.Is<string>(k => k.StartsWith(expectedPrefix, StringComparison.Ordinal)),
                "image/png",
                ValidPngBytes.Length,
                Arg.Any<CancellationToken>())
            .Returns(newUrl);

        using var stream = new MemoryStream(ValidPngBytes);
        var response = await _sut.UploadAvatarAsync(user.Id, stream, "pic.png", "text/html", ValidPngBytes.Length);

        Assert.Equal(newUrl, response.AvatarUrl);
        await _storage.Received(1).DeleteFileByUrlAsync(
            "http://localhost:9000/codelearn-media/avatars/victim.png",
            expectedPrefix,
            Arg.Any<CancellationToken>());
    }

    private static User CreateUser(string? avatarUrl) => new()
    {
        Id = Guid.NewGuid(),
        Code = "USR-261219AABBCC",
        Role = "Client",
        Email = "learner@codelearn.vn",
        PasswordHash = "hashed",
        FullName = "Nguyen Van A",
        AvatarUrl = avatarUrl
    };
}
