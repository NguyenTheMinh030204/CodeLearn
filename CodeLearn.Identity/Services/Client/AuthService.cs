using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CodeLearn.Identity.Data;
using CodeLearn.Identity.DTOs.Client;
using CodeLearn.Identity.Entities;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Notifications;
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
    IConfiguration configuration,
    INotificationDispatcher notificationDispatcher) : IAuthService
{
    private static readonly TimeSpan OtpTtl = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ResetOtpVerifiedTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan PendingRegisterTtl = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan OtpCooldownTtl = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RotatedRefreshMarkerTtl = TimeSpan.FromMinutes(15);
    private static readonly User DummyUser = new() { Email = "timing-guard@codelearn.local" };
    private static readonly string DummyPasswordHash =
        new PasswordHasher<User>().HashPassword(DummyUser, "CodeLearnTimingGuard!2026");
    private const int MaxOtpAttempts = 5;
    private const int MaxOtpSendPerSession = 5;
    private const int DefaultLoginMaxFailedAttempts = 5;
    private const int DefaultLoginFailWindowMinutes = 15;
    private const int DefaultLoginLockoutMinutes = 15;
    private const int GlobalLockoutMultiplier = 3;

    public async Task<RegisterResponse> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        var fullName = IdentityInputValidator.NormalizeAndValidateFullName(request.FullName);

        var email = IdentityInputValidator.NormalizeAndValidateEmail(request.Email);
        IdentityInputValidator.ValidateNewPassword(request.Password, "Mật khẩu");

        if (await db.Users.AnyAsync(u => u.Email == email, ct))
        {
            throw new ConflictException("Email này đã được đăng ký trên hệ thống.", "EMAIL_ALREADY_EXISTS");
        }

        // Chặn ghi đè thông tin đăng ký đang chờ xác thực để tránh lỗi chiếm quyền trước khi kích hoạt (Pre-hijacking).
        if (await redis.ExistsAsync(PendingRegisterKey(email)))
        {
            throw new ConflictException(
                "Email này đang chờ xác thực OTP. Vui lòng kiểm tra hộp thư hoặc sử dụng chức năng gửi lại mã OTP.",
                "REGISTRATION_PENDING");
        }

        if (await redis.ExistsAsync(OtpCooldownKey("verify", email)))
        {
            throw new AppException("Vui lòng đợi 60 giây trước khi gửi lại mã OTP.", 429, "OTP_COOLDOWN");
        }

        // Lưu tạm thông tin đăng ký vào Redis (TTL 15 phút), chỉ ghi vào bảng users khi xác thực OTP thành công.
        var tempUser = new User { Email = email, FullName = fullName };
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
        var email = IdentityInputValidator.NormalizeAndValidateEmail(request.Email);
        var otp = ValidateOtpFormat(request.Otp);

        if (await db.Users.AnyAsync(u => u.Email == email, ct))
        {
            throw new ConflictException("Email này đã được xác thực và đăng ký trên hệ thống.", "EMAIL_ALREADY_EXISTS");
        }

        var pendingJson = await redis.GetAsync(PendingRegisterKey(email));
        var pending = DeserializeEntry<PendingRegistrationEntry>(pendingJson)
            ?? throw new AppException("Phiên đăng ký đã hết hạn, vui lòng đăng ký lại.", 400, "REGISTRATION_EXPIRED");

        var otpJson = await redis.GetAsync(OtpKey("verify", email));
        var otpEntry = DeserializeEntry<OtpCacheEntry>(otpJson)
            ?? throw new AppException("Mã OTP đã hết hạn hoặc không tồn tại. Vui lòng gửi lại mã mới.", 400, "INVALID_OR_EXPIRED_OTP");

        if (!VerifyHash(otpEntry.OtpHash, otp))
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
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            if (await db.Users.AsNoTracking().AnyAsync(u => u.Email == email, ct))
            {
                throw new ConflictException("Email này đã được xác thực và đăng ký trên hệ thống.", "EMAIL_ALREADY_EXISTS");
            }

            // Thử sinh lại mã Code nếu xảy ra xung đột hi hữu trên unique index code.
            user.Code = GenerateUserCode();
            await db.SaveChangesAsync(ct);
        }

        await redis.DeleteAsync(PendingRegisterKey(email));
        await redis.DeleteAsync(OtpKey("verify", email));
        await redis.DeleteAsync(OtpCooldownKey("verify", email));
        await redis.DeleteAsync(OtpAttemptsKey("verify", email));
        await redis.DeleteAsync(OtpSendCountKey("verify", email));

        await notificationDispatcher.DispatchAsync(new NotificationMessage(
            user.Id,
            NotificationCategories.System,
            "Chào mừng bạn đến với CodeLearn",
            "Tài khoản của bạn đã được xác thực thành công. Hãy bắt đầu khám phá khóa học và luyện tập lập trình ngay hôm nay.",
            "/app/courses"), ct);
    }

    public async Task ResendOtpAsync(ResendOtpRequest request, CancellationToken ct = default)
    {
        var email = IdentityInputValidator.NormalizeAndValidateEmail(request.Email);
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
        {
            throw new ConflictException("Email này đã được xác thực và đăng ký trên hệ thống.", "EMAIL_ALREADY_EXISTS");
        }

        if (!await redis.ExistsAsync(PendingRegisterKey(email)))
        {
            throw new AppException("Phiên đăng ký đã hết hạn, vui lòng đăng ký lại.", 400, "REGISTRATION_EXPIRED");
        }

        if (await HasExceededOtpSendLimitAsync("verify", email))
        {
            throw new AppException(
                "Bạn đã vượt quá giới hạn 5 lần gửi mã OTP cho phiên đăng ký này. Vui lòng đợi phiên hết hạn để đăng ký lại.",
                429,
                "TOO_MANY_OTP_REQUESTS");
        }

        if (await redis.ExistsAsync(OtpCooldownKey("verify", email)))
        {
            throw new AppException("Vui lòng đợi 60 giây trước khi gửi lại mã OTP.", 429, "OTP_COOLDOWN");
        }

        await IssueOtpAsync(email, "verify", "CodeLearn — Gửi lại mã xác thực email", "Xác thực tài khoản", ct);
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request, string? clientIp = null, CancellationToken ct = default)
    {
        var email = IdentityInputValidator.NormalizeAndValidateEmail(request.Email);
        var normalizedIp = string.IsNullOrWhiteSpace(clientIp) ? null : clientIp.Trim();
        if (string.IsNullOrEmpty(request.Password))
        {
            throw new AppException("Mật khẩu không được để trống.", 400, "VALIDATION_ERROR");
        }

        if (request.Password.Length > IdentityInputValidator.MaxPasswordLength)
        {
            throw new AppException(
                $"Mật khẩu không được vượt quá {IdentityInputValidator.MaxPasswordLength} ký tự.",
                400,
                "VALIDATION_ERROR");
        }

        await EnsureLoginNotLockedAsync(email, normalizedIp);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null)
        {
            // Equalizes PBKDF2 work when the account does not exist to mitigate timing-based account enumeration.
            _ = passwordHasher.VerifyHashedPassword(DummyUser, DummyPasswordHash, request.Password);
            await HandleFailedLoginAttemptAsync(email, normalizedIp);
        }

        var verifyResult = passwordHasher.VerifyHashedPassword(user!, user!.PasswordHash, request.Password);
        if (verifyResult == PasswordVerificationResult.Failed)
        {
            await HandleFailedLoginAttemptAsync(email, normalizedIp);
        }

        EnsureUserCanAccess(user!);

        if (verifyResult == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user!.PasswordHash = passwordHasher.HashPassword(user, request.Password);
            await db.SaveChangesAsync(ct);
        }

        await redis.DeleteAsync(LoginFailKey(email));
        if (normalizedIp is not null)
        {
            await redis.DeleteAsync(LoginScopedFailKey(email, normalizedIp));
        }

        var sessionId = Guid.NewGuid().ToString("N");
        var (accessToken, expiresInSeconds) = tokenService.GenerateAccessToken(user!, sessionId);
        var refreshToken = tokenService.GenerateRefreshToken();
        await tokenService.StoreSessionAsync(user!, sessionId, refreshToken, GetRefreshTtl());

        return new LoginResponse(accessToken, refreshToken, expiresInSeconds, user!.ToDto());
    }

    public async Task<TokenResponse> RefreshTokenAsync(RefreshTokenRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            throw new UnauthorizedException("Refresh token không hợp lệ.", "INVALID_REFRESH_TOKEN");
        }

        // Atomic GETDEL prevents concurrent refresh race conditions.
        var tokenHash = tokenService.HashToken(request.RefreshToken.Trim());
        var rawValue = await redis.GetAndDeleteAsync(tokenService.RefreshKey(tokenHash));
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            var replayedUserRaw = await redis.GetAsync(tokenService.RotatedRefreshKey(tokenHash));
            if (Guid.TryParse(replayedUserRaw, out var replayedUserId))
            {
                await tokenService.RevokeSessionAsync(replayedUserId);
                await redis.DeleteAsync(tokenService.RotatedRefreshKey(tokenHash));
                throw new UnauthorizedException(
                    "Phát hiện sử dụng lại refresh token đã thu hồi. Phiên đăng nhập đã bị vô hiệu hóa.",
                    "INVALID_REFRESH_TOKEN");
            }

            throw new UnauthorizedException("Phiên đăng nhập đã hết hạn hoặc không hợp lệ.", "INVALID_REFRESH_TOKEN");
        }

        var parts = rawValue.Split('|');
        if (parts.Length != 2 || !Guid.TryParse(parts[0], out var userId) || string.IsNullOrWhiteSpace(parts[1]))
        {
            throw new UnauthorizedException("Phiên đăng nhập không hợp lệ.", "INVALID_REFRESH_TOKEN");
        }

        var oldSessionId = parts[1];
        if (!await tokenService.IsSessionValidAsync(userId, oldSessionId))
        {
            throw new UnauthorizedException("Phiên đăng nhập đã hết hạn hoặc bị thay thế.", "INVALID_REFRESH_TOKEN");
        }

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new UnauthorizedException("Tài khoản không tồn tại.", "INVALID_REFRESH_TOKEN");

        EnsureUserCanAccess(user);

        var newSessionId = Guid.NewGuid().ToString("N");
        var (accessToken, expiresInSeconds) = tokenService.GenerateAccessToken(user, newSessionId);
        var newRefreshToken = tokenService.GenerateRefreshToken();
        await tokenService.StoreSessionAsync(user, newSessionId, newRefreshToken, GetRefreshTtl());
        await redis.SetAsync(tokenService.RotatedRefreshKey(tokenHash), userId.ToString(), RotatedRefreshMarkerTtl);

        return new TokenResponse(accessToken, newRefreshToken, expiresInSeconds);
    }

    public async Task LogoutAsync(Guid userId, LogoutRequest request, CancellationToken ct = default)
    {
        await tokenService.RevokeSessionAsync(userId, request.RefreshToken);
    }

    public async Task ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct = default)
    {
        var email = IdentityInputValidator.NormalizeAndValidateEmail(request.Email);
        var exists = await db.Users.AsNoTracking().AnyAsync(u => u.Email == email, ct);
        if (!exists)
        {
            // Không tiết lộ email có tồn tại trong hệ thống hay không.
            return;
        }

        if (!await redis.ExistsAsync(OtpCooldownKey("reset", email)) &&
            !await HasExceededOtpSendLimitAsync("reset", email))
        {
            await IssueOtpAsync(email, "reset", "CodeLearn — Đặt lại mật khẩu", "Đặt lại mật khẩu", ct);
        }
    }

    public async Task VerifyResetOtpAsync(VerifyResetOtpRequest request, CancellationToken ct = default)
    {
        var email = IdentityInputValidator.NormalizeAndValidateEmail(request.Email);
        var otp = ValidateOtpFormat(request.Otp);

        var otpKey = OtpKey("reset", email);
        var rawJson = await redis.GetAsync(otpKey);
        var entry = DeserializeEntry<OtpCacheEntry>(rawJson)
            ?? throw new AppException("Mã OTP không tồn tại hoặc đã hết hạn.", 400, "INVALID_OR_EXPIRED_OTP");

        if (!VerifyHash(entry.OtpHash, otp))
        {
            await HandleFailedOtpAttemptAsync("reset", email, otpKey, entry.IsVerified ? ResetOtpVerifiedTtl : OtpTtl);
        }

        // Extend TTL once upon successful OTP verification so callers cannot indefinitely prolong expiration.
        if (!entry.IsVerified)
        {
            var verifiedJson = JsonSerializer.Serialize(entry with { IsVerified = true });
            await redis.SetAsync(otpKey, verifiedJson, ResetOtpVerifiedTtl);
            await redis.DeleteAsync(OtpAttemptsKey("reset", email));
        }
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default)
    {
        var email = IdentityInputValidator.NormalizeAndValidateEmail(request.Email);
        var otp = ValidateOtpFormat(request.Otp);
        IdentityInputValidator.ValidateNewPassword(request.NewPassword, "Mật khẩu mới");

        var otpKey = OtpKey("reset", email);
        var rawJson = await redis.GetAsync(otpKey);
        var entry = DeserializeEntry<OtpCacheEntry>(rawJson)
            ?? throw new AppException("Mã OTP không tồn tại hoặc đã hết hạn.", 400, "INVALID_OR_EXPIRED_OTP");

        if (!VerifyHash(entry.OtpHash, otp))
        {
            await HandleFailedOtpAttemptAsync("reset", email, otpKey, entry.IsVerified ? ResetOtpVerifiedTtl : OtpTtl);
        }

        // Atomic GETDEL after hash verification prevents concurrent reset-password replays without letting wrong guesses delete a valid OTP.
        var consumedJson = await redis.GetAndDeleteAsync(otpKey);
        var consumedEntry = DeserializeEntry<OtpCacheEntry>(consumedJson);
        if (consumedEntry is null || !VerifyHash(consumedEntry.OtpHash, otp))
        {
            throw new AppException("Mã OTP không tồn tại hoặc đã hết hạn.", 400, "INVALID_OR_EXPIRED_OTP");
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct)
            ?? throw new NotFoundException("Không tìm thấy tài khoản.", "USER_NOT_FOUND");

        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        await db.SaveChangesAsync(ct);

        await redis.DeleteAsync(OtpCooldownKey("reset", email));
        await redis.DeleteAsync(OtpAttemptsKey("reset", email));
        await redis.DeleteAsync(OtpSendCountKey("reset", email));
        await redis.DeleteAsync(LoginLockKey(email));
        await redis.DeleteAsync(LoginFailKey(email));
        await tokenService.RevokeSessionAsync(user.Id);

        await notificationDispatcher.DispatchAsync(new NotificationMessage(
            user.Id,
            NotificationCategories.System,
            "Mật khẩu tài khoản đã được đặt lại",
            "Mật khẩu của bạn vừa được đặt lại thành công. Nếu không phải bạn thực hiện, hãy liên hệ quản trị viên ngay.",
            "/app/profile"), ct);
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

        // Gửi email trước khi ghi cooldown để tránh khóa người dùng nếu SMTP gặp sự cố.
        await emailService.SendOtpEmailAsync(email, subject, otp, purpose, ct);

        await redis.SetAsync(OtpKey(type, email), payload, OtpTtl);
        await redis.SetAsync(OtpCooldownKey(type, email), "1", OtpCooldownTtl);
        await redis.IncrementAsync(OtpSendCountKey(type, email), PendingRegisterTtl);
        await redis.DeleteAsync(OtpAttemptsKey(type, email));
    }

    private async Task<bool> HasExceededOtpSendLimitAsync(string type, string email)
    {
        var raw = await redis.GetAsync(OtpSendCountKey(type, email));
        return int.TryParse(raw, out var count) && count >= MaxOtpSendPerSession;
    }

    private TimeSpan GetRefreshTtl()
    {
        var refreshDays = configuration.GetValue("Jwt:RefreshTokenExpirationDays", 7);
        return TimeSpan.FromDays(refreshDays);
    }

    private static string ValidateOtpFormat(string? rawOtp)
    {
        if (string.IsNullOrWhiteSpace(rawOtp))
        {
            throw new AppException("Mã OTP không được để trống.", 400, "VALIDATION_ERROR");
        }

        var otp = rawOtp.Trim();
        if (otp.Length != 6 || !otp.All(char.IsDigit))
        {
            throw new AppException("Mã OTP phải gồm đúng 6 chữ số.", 400, "VALIDATION_ERROR");
        }

        return otp;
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

    private sealed record OtpCacheEntry(
        string Email,
        string Purpose,
        string OtpHash,
        DateTimeOffset CreatedAt,
        bool IsVerified = false);
    private sealed record PendingRegistrationEntry(string FullName, string Email, string PasswordHash, DateTimeOffset CreatedAt);

    private static string GenerateUserCode() =>
        $"USR-{DateTimeOffset.UtcNow:yyMMdd}{RandomNumberGenerator.GetHexString(6)}";

    private async Task HandleFailedOtpAttemptAsync(
        string type,
        string email,
        string targetKeyToInvalidate,
        TimeSpan? attemptsTtl = null)
    {
        var attemptsKey = OtpAttemptsKey(type, email);
        var attempts = await redis.IncrementAsync(attemptsKey, attemptsTtl ?? OtpTtl);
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

    private async Task EnsureLoginNotLockedAsync(string email, string? clientIp)
    {
        await ThrowIfLockedAsync(LoginLockKey(email));
        if (clientIp is not null)
        {
            await ThrowIfLockedAsync(LoginScopedLockKey(email, clientIp));
        }
    }

    private async Task ThrowIfLockedAsync(string lockKey)
    {
        var rawLockedUntil = await redis.GetAsync(lockKey);
        if (string.IsNullOrEmpty(rawLockedUntil))
        {
            return;
        }

        var (_, _, lockoutMinutes) = GetLoginLockoutSettings();
        var remainingMinutes = lockoutMinutes;
        if (long.TryParse(rawLockedUntil, out var lockedUntilUnix))
        {
            var remaining = DateTimeOffset.FromUnixTimeSeconds(lockedUntilUnix) - DateTimeOffset.UtcNow;
            remainingMinutes = Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes));
        }

        throw new AppException(
            $"Bạn đã nhập sai mật khẩu quá nhiều lần. Vui lòng thử lại sau {remainingMinutes} phút.",
            429,
            "TOO_MANY_LOGIN_ATTEMPTS");
    }

    // Applies strict lockout per (email, ip) and a higher global per-email cap to resist both single-IP lockout DoS and distributed stuffing.
    private async Task HandleFailedLoginAttemptAsync(string email, string? clientIp)
    {
        var (maxAttempts, windowMinutes, lockoutMinutes) = GetLoginLockoutSettings();
        var windowDuration = TimeSpan.FromMinutes(windowMinutes);
        var lockoutDuration = TimeSpan.FromMinutes(lockoutMinutes);

        if (clientIp is not null)
        {
            var scopedFailKey = LoginScopedFailKey(email, clientIp);
            var scopedAttempts = await redis.IncrementAsync(scopedFailKey, windowDuration);
            if (scopedAttempts >= maxAttempts)
            {
                var lockedUntilUnix = DateTimeOffset.UtcNow.Add(lockoutDuration).ToUnixTimeSeconds();
                await redis.SetAsync(LoginScopedLockKey(email, clientIp), lockedUntilUnix.ToString(), lockoutDuration);
                await redis.DeleteAsync(scopedFailKey);

                throw new AppException(
                    $"Bạn đã nhập sai mật khẩu quá {maxAttempts} lần. Vui lòng thử lại sau {lockoutMinutes} phút.",
                    429,
                    "TOO_MANY_LOGIN_ATTEMPTS");
            }

            var globalFailKey = LoginFailKey(email);
            var globalMaxAttempts = maxAttempts * GlobalLockoutMultiplier;
            var globalAttempts = await redis.IncrementAsync(globalFailKey, windowDuration);
            if (globalAttempts >= globalMaxAttempts)
            {
                var lockedUntilUnix = DateTimeOffset.UtcNow.Add(lockoutDuration).ToUnixTimeSeconds();
                await redis.SetAsync(LoginLockKey(email), lockedUntilUnix.ToString(), lockoutDuration);
                await redis.DeleteAsync(globalFailKey);

                throw new AppException(
                    $"Bạn đã nhập sai mật khẩu quá nhiều lần. Vui lòng thử lại sau {lockoutMinutes} phút.",
                    429,
                    "TOO_MANY_LOGIN_ATTEMPTS");
            }
        }
        else
        {
            var failKey = LoginFailKey(email);
            var attempts = await redis.IncrementAsync(failKey, windowDuration);
            if (attempts >= maxAttempts)
            {
                var lockedUntilUnix = DateTimeOffset.UtcNow.Add(lockoutDuration).ToUnixTimeSeconds();
                await redis.SetAsync(LoginLockKey(email), lockedUntilUnix.ToString(), lockoutDuration);
                await redis.DeleteAsync(failKey);

                throw new AppException(
                    $"Bạn đã nhập sai mật khẩu quá {maxAttempts} lần. Vui lòng thử lại sau {lockoutMinutes} phút.",
                    429,
                    "TOO_MANY_LOGIN_ATTEMPTS");
            }
        }

        throw new UnauthorizedException("Email hoặc mật khẩu không chính xác.", "INVALID_CREDENTIALS");
    }

    private (int MaxAttempts, int WindowMinutes, int LockoutMinutes) GetLoginLockoutSettings()
    {
        var maxAttempts = Math.Max(1, configuration.GetValue("AuthSecurity:LoginMaxFailedAttempts", DefaultLoginMaxFailedAttempts));
        var windowMinutes = Math.Max(1, configuration.GetValue("AuthSecurity:LoginFailWindowMinutes", DefaultLoginFailWindowMinutes));
        var lockoutMinutes = Math.Max(1, configuration.GetValue("AuthSecurity:LoginLockoutMinutes", DefaultLoginLockoutMinutes));
        return (maxAttempts, windowMinutes, lockoutMinutes);
    }

    private static string PendingRegisterKey(string email) => $"pending:register:{email}";
    private static string OtpKey(string type, string email) => $"otp:{type}:{email}";
    private static string OtpCooldownKey(string type, string email) => $"otp:cooldown:{type}:{email}";
    private static string OtpAttemptsKey(string type, string email) => $"otp:attempts:{type}:{email}";
    private static string OtpSendCountKey(string type, string email) => $"otp:sends:{type}:{email}";
    private static string LoginFailKey(string email) => $"auth:login:fail:{email}";
    private static string LoginLockKey(string email) => $"auth:login:lock:{email}";
    private static string LoginScopedFailKey(string email, string ip) => $"auth:login:fail:{email}:{ip}";
    private static string LoginScopedLockKey(string email, string ip) => $"auth:login:lock:{email}:{ip}";
}
