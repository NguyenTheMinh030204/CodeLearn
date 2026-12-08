using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CodeLearn.Identity.Data;
using CodeLearn.Identity.DTOs.Client;
using CodeLearn.Identity.Entities;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace CodeLearn.Identity.Services.Client;

public sealed class AuthService(
    IIdentityDbContext db,
    IPasswordHasher<User> passwordHasher,
    ITokenService tokenService,
    IEmailService emailService,
    IRedisCacheService redis,
    IConfiguration configuration) : IAuthService
{
    private static readonly TimeSpan OtpTtl = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan PendingRegisterTtl = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan OtpCooldownTtl = TimeSpan.FromSeconds(60);
    private const int MaxOtpAttempts = 5;

    public async Task<RegisterResponse> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.FullName) || string.IsNullOrWhiteSpace(request.Email))
        {
            throw new AppException("Họ tên và email không được để trống.", 400, "VALIDATION_ERROR");
        }

        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 6)
        {
            throw new AppException("Mật khẩu phải có ít nhất 6 ký tự.", 400, "VALIDATION_ERROR");
        }

        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
        {
            throw new ConflictException("Email này đã được đăng ký trên hệ thống.", "EMAIL_ALREADY_EXISTS");
        }

        if (await redis.ExistsAsync(OtpCooldownKey("verify", email)))
        {
            throw new AppException("Vui lòng đợi 60 giây trước khi gửi lại mã OTP.", 429, "OTP_COOLDOWN");
        }

        // Lưu tạm thông tin đăng ký vào Redis (TTL 15 phút), chỉ ghi vào bảng users khi xác thực OTP thành công.
        var tempUser = new User { Email = email, FullName = request.FullName.Trim() };
        var passwordHash = passwordHasher.HashPassword(tempUser, request.Password);

        var pending = JsonSerializer.Serialize(new PendingRegistrationEntry(
            tempUser.FullName,
            email,
            passwordHash,
            DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7))));

        await redis.SetAsync(PendingRegisterKey(email), pending, PendingRegisterTtl);
        await IssueOtpAsync(email, "verify", "CodeLearn — Xác thực email đăng ký", "Xác thực tài khoản", ct);

        return new RegisterResponse(
            email,
            "Đăng ký thành công. Mã OTP xác thực (hiệu lực 2 phút) đã được gửi tới email.",
            (int)OtpTtl.TotalSeconds);
    }

    public async Task VerifyEmailAsync(VerifyEmailRequest request, CancellationToken ct = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
        {
            return;
        }

        var pendingJson = await redis.GetAsync(PendingRegisterKey(email));
        var pending = DeserializeEntry<PendingRegistrationEntry>(pendingJson)
            ?? throw new AppException("Phiên đăng ký đã hết hạn, vui lòng đăng ký lại.", 400, "REGISTRATION_EXPIRED");

        var otpJson = await redis.GetAsync(OtpKey("verify", email));
        var otpEntry = DeserializeEntry<OtpCacheEntry>(otpJson)
            ?? throw new AppException("Mã OTP đã hết hạn hoặc không tồn tại. Vui lòng gửi lại mã mới.", 400, "INVALID_OR_EXPIRED_OTP");

        if (!VerifyHash(otpEntry.OtpHash, request.Otp))
        {
            await HandleFailedOtpAttemptAsync("verify", email, OtpKey("verify", email));
        }

        var user = new User
        {
            Id = Guid.NewGuid(),
            Code = GenerateUserCode(),
            Role = "Client",
            Email = pending.Email,
            PasswordHash = pending.PasswordHash,
            FullName = pending.FullName,
            IsLocked = false
        };

        await db.Users.AddAsync(user, ct);
        await db.SaveChangesAsync(ct);

        await redis.DeleteAsync(PendingRegisterKey(email));
        await redis.DeleteAsync(OtpKey("verify", email));
        await redis.DeleteAsync(OtpCooldownKey("verify", email));
        await redis.DeleteAsync(OtpAttemptsKey("verify", email));
    }

    public async Task ResendOtpAsync(ResendOtpRequest request, CancellationToken ct = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
        {
            return;
        }

        if (!await redis.ExistsAsync(PendingRegisterKey(email)))
        {
            throw new AppException("Phiên đăng ký đã hết hạn, vui lòng đăng ký lại.", 400, "REGISTRATION_EXPIRED");
        }

        if (await redis.ExistsAsync(OtpCooldownKey("verify", email)))
        {
            throw new AppException("Vui lòng đợi 60 giây trước khi gửi lại mã OTP.", 429, "OTP_COOLDOWN");
        }

        await IssueOtpAsync(email, "verify", "CodeLearn — Gửi lại mã xác thực email", "Xác thực tài khoản", ct);
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null)
        {
            throw new UnauthorizedException("Email hoặc mật khẩu không chính xác.", "INVALID_CREDENTIALS");
        }

        var verifyResult = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verifyResult == PasswordVerificationResult.Failed)
        {
            throw new UnauthorizedException("Email hoặc mật khẩu không chính xác.", "INVALID_CREDENTIALS");
        }

        EnsureUserCanAccess(user);

        var (accessToken, expiresInSeconds) = tokenService.GenerateAccessToken(user);
        var refreshToken = tokenService.GenerateRefreshToken();
        await StoreSessionAndRefreshTokenAsync(user, refreshToken);

        return new LoginResponse(accessToken, refreshToken, expiresInSeconds, user.ToDto());
    }

    public async Task<TokenResponse> RefreshTokenAsync(RefreshTokenRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            throw new UnauthorizedException("Refresh token không hợp lệ.", "INVALID_REFRESH_TOKEN");
        }

        var redisKey = RefreshKey(request.RefreshToken);
        var userIdStr = await redis.GetAsync(redisKey);
        if (!Guid.TryParse(userIdStr, out var userId))
        {
            throw new UnauthorizedException("Phiên đăng nhập đã hết hạn hoặc không hợp lệ.", "INVALID_REFRESH_TOKEN");
        }

        // Thu hồi refresh token cũ ngay khi sử dụng để chống dùng lại token bị lộ.
        await redis.DeleteAsync(redisKey);

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new UnauthorizedException("Tài khoản không tồn tại.", "INVALID_REFRESH_TOKEN");

        EnsureUserCanAccess(user);

        var (accessToken, expiresInSeconds) = tokenService.GenerateAccessToken(user);
        var newRefreshToken = tokenService.GenerateRefreshToken();
        await StoreSessionAndRefreshTokenAsync(user, newRefreshToken);

        return new TokenResponse(accessToken, newRefreshToken, expiresInSeconds);
    }

    public async Task LogoutAsync(Guid userId, LogoutRequest request, CancellationToken ct = default)
    {
        // Luôn xóa session của user hiện tại từ JWT, đồng thời thu hồi refreshToken nếu được gửi kèm.
        await redis.DeleteAsync(SessionKey(userId));

        if (!string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            await redis.DeleteAsync(RefreshKey(request.RefreshToken));
        }
    }

    public async Task ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var exists = await db.Users.AsNoTracking().AnyAsync(u => u.Email == email, ct);
        if (!exists)
        {
            // Không tiết lộ email có tồn tại trong hệ thống hay không.
            return;
        }

        if (!await redis.ExistsAsync(OtpCooldownKey("reset", email)))
        {
            await IssueOtpAsync(email, "reset", "CodeLearn — Đặt lại mật khẩu", "Đặt lại mật khẩu", ct);
        }
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 6)
        {
            throw new AppException("Mật khẩu mới phải có ít nhất 6 ký tự.", 400, "VALIDATION_ERROR");
        }

        var email = request.Email.Trim().ToLowerInvariant();
        var rawJson = await redis.GetAsync(OtpKey("reset", email));
        var entry = DeserializeEntry<OtpCacheEntry>(rawJson)
            ?? throw new AppException("Mã OTP không tồn tại hoặc đã hết hạn.", 400, "INVALID_OR_EXPIRED_OTP");

        if (!VerifyHash(entry.OtpHash, request.Otp))
        {
            await HandleFailedOtpAttemptAsync("reset", email, OtpKey("reset", email));
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct)
            ?? throw new NotFoundException("Không tìm thấy tài khoản.", "USER_NOT_FOUND");

        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        await db.SaveChangesAsync(ct);
        await redis.DeleteAsync(OtpKey("reset", email));
        await redis.DeleteAsync(OtpAttemptsKey("reset", email));
    }

    private async Task IssueOtpAsync(string email, string type, string subject, string purpose, CancellationToken ct)
    {
        var otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

        // Chỉ lưu mã băm SHA-256 trên Redis để tránh lộ mã OTP gốc khi kiểm tra cache.
        var payload = JsonSerializer.Serialize(new OtpCacheEntry(
            email,
            purpose,
            HashOtp(otp),
            DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7))));

        await redis.SetAsync(OtpKey(type, email), payload, OtpTtl);
        await redis.SetAsync(OtpCooldownKey(type, email), "1", OtpCooldownTtl);
        await redis.DeleteAsync(OtpAttemptsKey(type, email));
        await emailService.SendOtpEmailAsync(email, subject, otp, purpose, ct);
    }

    private async Task StoreSessionAndRefreshTokenAsync(User user, string refreshToken)
    {
        var refreshDays = configuration.GetValue("Jwt:RefreshTokenExpirationDays", 7);
        var ttl = TimeSpan.FromDays(refreshDays);

        var sessionPayload = JsonSerializer.Serialize(new
        {
            userId = user.Id,
            code = user.Code,
            email = user.Email,
            role = user.Role,
            fullName = user.FullName,
            loginAt = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7))
        });

        await redis.SetAsync(RefreshKey(refreshToken), user.Id.ToString(), ttl);
        await redis.SetAsync(SessionKey(user.Id), sessionPayload, ttl);
    }

    private static void EnsureUserCanAccess(User user)
    {
        if (user.IsLocked)
        {
            var reason = string.IsNullOrWhiteSpace(user.LockedReason)
                ? "Tài khoản hiện đang bị khóa."
                : $"Tài khoản đã bị khóa: {user.LockedReason}";
            throw new ForbiddenException(reason, "ACCOUNT_LOCKED");
        }
    }

    private static T? DeserializeEntry<T>(string? rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson)) return default;
        try
        {
            return JsonSerializer.Deserialize<T>(rawJson);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static bool VerifyHashedOtp(string? rawJson, string inputOtp)
    {
        var entry = DeserializeEntry<OtpCacheEntry>(rawJson);
        return entry is not null && VerifyHash(entry.OtpHash, inputOtp);
    }

    private static bool VerifyHash(string expectedHexHash, string inputOtp)
    {
        if (string.IsNullOrEmpty(expectedHexHash) || string.IsNullOrWhiteSpace(inputOtp))
        {
            return false;
        }

        var expectedBytes = Convert.FromHexString(expectedHexHash);
        var actualBytes = Convert.FromHexString(HashOtp(inputOtp.Trim()));
        return expectedBytes.Length == actualBytes.Length &&
               CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }

    private static string HashOtp(string otp) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(otp)));

    private sealed record OtpCacheEntry(string Email, string Purpose, string OtpHash, DateTimeOffset CreatedAt);
    private sealed record PendingRegistrationEntry(string FullName, string Email, string PasswordHash, DateTimeOffset CreatedAt);

    private static string GenerateUserCode() =>
        $"USR-{DateTimeOffset.UtcNow:yyMMdd}{RandomNumberGenerator.GetInt32(1000, 10000)}";

    private async Task HandleFailedOtpAttemptAsync(string type, string email, string targetKeyToInvalidate)
    {
        var attemptsKey = OtpAttemptsKey(type, email);
        var attempts = await redis.IncrementAsync(attemptsKey, OtpTtl);
        if (attempts >= MaxOtpAttempts)
        {
            await redis.DeleteAsync(targetKeyToInvalidate);
            await redis.DeleteAsync(attemptsKey);
            throw new AppException(
                "Bạn đã nhập sai OTP quá 5 lần. Vui lòng yêu cầu mã OTP mới hoặc đăng ký lại.",
                429,
                "TOO_MANY_OTP_ATTEMPTS");
        }

        throw new AppException(
            $"Mã OTP không chính xác. Bạn còn {MaxOtpAttempts - attempts} lần thử.",
            400,
            "INVALID_OR_EXPIRED_OTP");
    }

    private static string PendingRegisterKey(string email) => $"pending:register:{email}";
    private static string OtpKey(string type, string email) => $"otp:{type}:{email}";
    private static string OtpCooldownKey(string type, string email) => $"otp:cooldown:{type}:{email}";
    private static string OtpAttemptsKey(string type, string email) => $"otp:attempts:{type}:{email}";
    private static string RefreshKey(string token) => $"refresh:{token}";
    private static string SessionKey(Guid userId) => $"session:{userId}";
}
