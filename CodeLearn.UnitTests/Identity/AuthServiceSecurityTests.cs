using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CodeLearn.Identity.Data;
using CodeLearn.Identity.DTOs.Client;
using CodeLearn.Identity.Entities;
using CodeLearn.Identity.Services.Client;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Notifications;
using CodeLearn.UnitTests.TestHelpers;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using NSubstitute;

namespace CodeLearn.UnitTests.Identity;

public sealed class AuthServiceSecurityTests
{
    private readonly IIdentityDbContext _db = Substitute.For<IIdentityDbContext>();
    private readonly IPasswordHasher<User> _passwordHasher = Substitute.For<IPasswordHasher<User>>();
    private readonly ITokenService _tokenService = Substitute.For<ITokenService>();
    private readonly IEmailService _emailService = Substitute.For<IEmailService>();
    private readonly IRedisCacheService _redis = Substitute.For<IRedisCacheService>();
    private readonly IConfiguration _configuration = new ConfigurationBuilder().Build();
    private readonly INotificationDispatcher _notifications = Substitute.For<INotificationDispatcher>();
    private readonly AuthService _sut;

    public AuthServiceSecurityTests()
    {
        _tokenService.HashToken(Arg.Any<string>()).Returns(ci => $"HASH_{ci.Arg<string>()}");
        _tokenService.RefreshKey(Arg.Any<string>()).Returns(ci => $"refresh:{ci.Arg<string>()}");
        _tokenService.RotatedRefreshKey(Arg.Any<string>()).Returns(ci => $"refresh:rotated:{ci.Arg<string>()}");

        _sut = new AuthService(_db, _passwordHasher, _tokenService, _emailService, _redis, _configuration, _notifications);
    }

    [Fact]
    public async Task RefreshTokenAsync_ReplayedRotatedToken_RevokesEntireUserSession()
    {
        var userId = Guid.NewGuid();
        const string rawToken = "rotated-refresh-token";
        var tokenHash = $"HASH_{rawToken}";

        _redis.GetAndDeleteAsync($"refresh:{tokenHash}").Returns((string?)null);
        _redis.GetAsync($"refresh:rotated:{tokenHash}").Returns(userId.ToString());

        var ex = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            _sut.RefreshTokenAsync(new RefreshTokenRequest(rawToken)));

        Assert.Equal("INVALID_REFRESH_TOKEN", ex.ErrorCode);
        await _tokenService.Received(1).RevokeSessionAsync(userId, null);
        await _redis.Received(1).DeleteAsync($"refresh:rotated:{tokenHash}");
    }

    [Fact]
    public async Task RefreshTokenAsync_ValidToken_StoresRotatedReplayMarker()
    {
        var user = CreateUser();
        const string oldToken = "valid-refresh-token";
        var oldHash = $"HASH_{oldToken}";

        _redis.GetAndDeleteAsync($"refresh:{oldHash}").Returns($"{user.Id}|old-session");
        _tokenService.IsSessionValidAsync(user.Id, "old-session").Returns(true);
        var users = MockDbSetFactory.Create(user);
        _db.Users.Returns(users);
        _tokenService.GenerateAccessToken(user, Arg.Any<string>()).Returns(("new-jwt", 1800));
        _tokenService.GenerateRefreshToken().Returns("new-refresh-token");

        var response = await _sut.RefreshTokenAsync(new RefreshTokenRequest(oldToken));

        Assert.Equal("new-jwt", response.AccessToken);
        await _redis.Received(1).SetAsync(
            $"refresh:rotated:{oldHash}",
            user.Id.ToString(),
            TimeSpan.FromMinutes(15));
    }

    [Fact]
    public async Task VerifyResetOtpAsync_CalledTwice_ExtendsTtlOnlyOnce()
    {
        const string email = "learner@codelearn.vn";
        const string otp = "123456";
        var otpHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(otp)));
        var alreadyVerifiedJson = JsonSerializer.Serialize(new
        {
            Email = email,
            Purpose = "Đặt lại mật khẩu",
            OtpHash = otpHash,
            CreatedAt = DateTimeOffset.UtcNow,
            IsVerified = true
        });

        _redis.GetAsync($"otp:reset:{email}").Returns(alreadyVerifiedJson);

        await _sut.VerifyResetOtpAsync(new VerifyResetOtpRequest(email, otp));

        await _redis.DidNotReceive().SetAsync($"otp:reset:{email}", Arg.Any<string>(), Arg.Any<TimeSpan?>());
    }

    [Fact]
    public async Task ResetPasswordAsync_ConcurrentRaceWhenGetAndDeleteReturnsNull_ThrowsInvalidOrExpiredOtp()
    {
        const string email = "learner@codelearn.vn";
        const string otp = "654321";
        var otpHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(otp)));
        var entryJson = JsonSerializer.Serialize(new
        {
            Email = email,
            Purpose = "Đặt lại mật khẩu",
            OtpHash = otpHash,
            CreatedAt = DateTimeOffset.UtcNow,
            IsVerified = true
        });

        _redis.GetAsync($"otp:reset:{email}").Returns(entryJson);
        _redis.GetAndDeleteAsync($"otp:reset:{email}").Returns((string?)null);

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            _sut.ResetPasswordAsync(new ResetPasswordRequest(email, otp, "NewStrong@123")));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("INVALID_OR_EXPIRED_OTP", ex.ErrorCode);
        await _db.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResetPasswordAsync_WrongOtpAfterVerification_UsesFiveMinuteAttemptsTtl()
    {
        const string email = "learner@codelearn.vn";
        var otpHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("654321")));
        var entryJson = JsonSerializer.Serialize(new
        {
            Email = email,
            Purpose = "Đặt lại mật khẩu",
            OtpHash = otpHash,
            CreatedAt = DateTimeOffset.UtcNow,
            IsVerified = true
        });

        _redis.GetAsync($"otp:reset:{email}").Returns(entryJson);
        _redis.IncrementAsync($"otp:attempts:reset:{email}", TimeSpan.FromMinutes(5)).Returns(1);

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            _sut.ResetPasswordAsync(new ResetPasswordRequest(email, "000000", "NewStrong@123")));

        Assert.Equal("INVALID_OR_EXPIRED_OTP", ex.ErrorCode);
        await _redis.Received(1).IncrementAsync($"otp:attempts:reset:{email}", TimeSpan.FromMinutes(5));
        await _redis.DidNotReceive().GetAndDeleteAsync($"otp:reset:{email}");
    }

    [Fact]
    public async Task LoginAsync_UnknownEmail_StillExecutesDummyPasswordVerification()
    {
        var users = MockDbSetFactory.Create<User>();
        _db.Users.Returns(users);
        _redis.IncrementAsync(Arg.Any<string>(), Arg.Any<TimeSpan?>()).Returns(1);

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            _sut.LoginAsync(new LoginRequest("missing@codelearn.vn", "SomePass@123"), "10.0.0.1"));

        _passwordHasher.Received(1).VerifyHashedPassword(
            Arg.Any<User>(),
            Arg.Is<string>(h => !string.IsNullOrEmpty(h)),
            "SomePass@123");
    }

    [Fact]
    public async Task LoginAsync_SuccessRehashNeeded_UpdatesPasswordHashAndSaves()
    {
        var user = CreateUser();
        var users = MockDbSetFactory.Create(user);
        _db.Users.Returns(users);
        _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, "StrongPass@123")
            .Returns(PasswordVerificationResult.SuccessRehashNeeded);
        _passwordHasher.HashPassword(user, "StrongPass@123").Returns("upgraded-hash");
        _tokenService.GenerateAccessToken(user, Arg.Any<string>()).Returns(("jwt", 1800));
        _tokenService.GenerateRefreshToken().Returns("refresh");

        await _sut.LoginAsync(new LoginRequest(user.Email, "StrongPass@123"), "10.0.0.2");

        Assert.Equal("upgraded-hash", user.PasswordHash);
        await _db.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoginAsync_ScopedIpLockout_BlocksAttackerIpWithoutBlockingLegitimateIp()
    {
        var user = CreateUser();
        var users = MockDbSetFactory.Create(user);
        _db.Users.Returns(users);
        _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, "StrongPass@123")
            .Returns(PasswordVerificationResult.Success);
        _tokenService.GenerateAccessToken(user, Arg.Any<string>()).Returns(("jwt", 1800));
        _tokenService.GenerateRefreshToken().Returns("refresh");

        var lockedUntil = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds().ToString();
        _redis.GetAsync($"auth:login:lock:{user.Email}:198.51.100.10").Returns(lockedUntil);
        _redis.GetAsync($"auth:login:lock:{user.Email}:203.0.113.5").Returns((string?)null);
        _redis.GetAsync($"auth:login:lock:{user.Email}").Returns((string?)null);

        var attackerEx = await Assert.ThrowsAsync<AppException>(() =>
            _sut.LoginAsync(new LoginRequest(user.Email, "StrongPass@123"), "198.51.100.10"));
        Assert.Equal(429, attackerEx.StatusCode);

        var legitResponse = await _sut.LoginAsync(new LoginRequest(user.Email, "StrongPass@123"), "203.0.113.5");
        Assert.Equal("jwt", legitResponse.AccessToken);
    }

    private static User CreateUser() => new()
    {
        Id = Guid.NewGuid(),
        Code = "USR-261219112233",
        Role = "Client",
        Email = "learner@codelearn.vn",
        PasswordHash = "legacy-hash",
        FullName = "Learner Test",
        IsLocked = false
    };
}
