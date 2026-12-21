using CodeLearn.Identity.Data;
using CodeLearn.Identity.DTOs.Client;
using CodeLearn.Identity.Entities;
using CodeLearn.Shared.Caching;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Notifications;
using CodeLearn.Shared.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace CodeLearn.Identity.Services.Client;

public sealed class ProfileService(
    IIdentityDbContext db,
    IPasswordHasher<User> passwordHasher,
    IStorageService storageService,
    ITokenService tokenService,
    IRedisCacheService redis,
    IConfiguration configuration,
    INotificationDispatcher notificationDispatcher) : IProfileService
{
    private const long MaxAvatarSizeBytes = 2 * 1024 * 1024;
    private const int DefaultChangePasswordMaxFailedAttempts = 5;
    private const int DefaultChangePasswordFailWindowMinutes = 15;

    private static readonly HashSet<string> AllowedGenders = ["Male", "Female", "Other"];

    public async Task<UserDto> GetMeAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy người dùng.", "USER_NOT_FOUND");

        return user.ToDto();
    }

    public async Task<UserDto> UpdateMeAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct = default)
    {
        var fullName = IdentityInputValidator.NormalizeAndValidateFullName(request.FullName);
        var phoneNumber = IdentityInputValidator.NormalizeAndValidatePhoneNumber(request.PhoneNumber);

        if(phoneNumber is not null)
        {
            var phoneExists = await db.Users.AsNoTracking()
                .AnyAsync(u => u.PhoneNumber == phoneNumber && u.Id != userId, ct); 
            
            if(phoneExists)
            {
                throw new ConflictException("Số điện thoại này đã được sử dụng bởi tài khoản khác.", "PHONE_NUMBER_ALREADY_EXISTS");
            }
        }

        {
            var existingUser = await db.Users.AsNoTracking()
                .FirstOrDefaultAsync(u => u.PhoneNumber == phoneNumber && u.Id != userId, ct);

            if (existingUser is not null)
            {
                throw new AppException("Số điện thoại đã được sử dụng bởi người dùng khác.", 400, "PHONE_NUMBER_ALREADY_EXISTS");
            }
        }
        if (!string.IsNullOrWhiteSpace(request.Gender) && !AllowedGenders.Contains(request.Gender.Trim()))
        {
            throw new AppException("Giới tính phải thuộc giá trị Male, Female hoặc Other.", 400, "VALIDATION_ERROR");
        }

        if (request.DateOfBirth.HasValue)
        {
            var todayVn = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
            if (request.DateOfBirth.Value < new DateOnly(1900, 1, 1) || request.DateOfBirth.Value > todayVn)
            {
                throw new AppException("Ngày sinh không hợp lệ.", 400, "VALIDATION_ERROR");
            }
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy người dùng.", "USER_NOT_FOUND");

        // Chặn IDOR lưu trữ: chỉ cho xóa ảnh đại diện hoặc giữ nguyên URL cũ, không cho tự gán URL tùy ý.
        if (request.AvatarUrl is not null)
        {
            var trimmedUrl = request.AvatarUrl.Trim();
            if (trimmedUrl.Length == 0)
            {
                user.AvatarUrl = null;
            }
            else if (!string.Equals(trimmedUrl, user.AvatarUrl, StringComparison.Ordinal))
            {
                throw new AppException(
                    "Không thể tự ý thay đổi đường dẫn ảnh đại diện. Vui lòng sử dụng chức năng tải ảnh lên.",
                    400,
                    "VALIDATION_ERROR");
            }
        }

        user.FullName = fullName;
        user.PhoneNumber = phoneNumber;
        user.Gender = string.IsNullOrWhiteSpace(request.Gender) ? null : request.Gender.Trim();
        user.DateOfBirth = request.DateOfBirth;
        user.Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch(DbUpdateException ex) when (ex.InnerException is PostgresException {SqlState:PostgresErrorCodes.UniqueViolation})
        {
            throw new ConflictException("Số điện thoại này đã được sử dụng bởi tài khoản khác", "PHONE_NUMBER_ALREADY_EXISTS");
        }
        return user.ToDto();
    }

    public async Task<UploadAvatarResponse> UploadAvatarAsync(
        Guid userId,
        Stream fileStream,
        string fileName,
        string contentType,
        long fileSize,
        CancellationToken ct = default)
    {
        var validatedImage = await ImageUploadValidator.ValidateAsync(
            fileStream,
            fileName,
            fileSize,
            MaxAvatarSizeBytes,
            "Ảnh đại diện phải nhỏ hơn hoặc bằng 2MB.",
            ct: ct);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy người dùng.", "USER_NOT_FOUND");

        var oldAvatarUrl = user.AvatarUrl;
        var ownedPrefix = $"avatars/{user.Id:N}-";
        var objectName = $"{ownedPrefix}{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}{validatedImage.Extension}";
        var url = await storageService.UploadFileAsync(fileStream, objectName, validatedImage.CanonicalContentType, fileSize, ct);

        user.AvatarUrl = url;
        await db.SaveChangesAsync(ct);

        if (!string.IsNullOrWhiteSpace(oldAvatarUrl) && oldAvatarUrl != url)
        {
            try
            {
                await storageService.DeleteFileByUrlAsync(oldAvatarUrl, ownedPrefix, ct);
            }
            catch
            {
                // Xóa ảnh cũ nếu được, lỗi thì bỏ qua vì DB đã cập nhật URL mới.
            }
        }

        return new UploadAvatarResponse(url);
    }

    public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(request.CurrentPassword))
        {
            throw new AppException("Mật khẩu hiện tại không được để trống.", 400, "VALIDATION_ERROR");
        }

        if (request.CurrentPassword.Length > IdentityInputValidator.MaxPasswordLength)
        {
            throw new AppException(
                $"Mật khẩu hiện tại không được vượt quá {IdentityInputValidator.MaxPasswordLength} ký tự.",
                400,
                "VALIDATION_ERROR");
        }

        IdentityInputValidator.ValidateNewPassword(request.NewPassword, "Mật khẩu mới");

        if (request.CurrentPassword == request.NewPassword)
        {
            throw new AppException("Mật khẩu mới phải khác mật khẩu hiện tại.", 400, "SAME_PASSWORD");
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy người dùng.", "USER_NOT_FOUND");

        var check = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword);
        if (check == PasswordVerificationResult.Failed)
        {
            await HandleFailedChangePasswordAttemptAsync(user.Id);
        }

        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        await db.SaveChangesAsync(ct);
        await redis.DeleteAsync(ChangePasswordFailKey(user.Id));
        await tokenService.RevokeSessionAsync(user.Id);

        await notificationDispatcher.DispatchAsync(new NotificationMessage(
            user.Id,
            NotificationCategories.System,
            "Mật khẩu tài khoản đã được thay đổi",
            "Mật khẩu đăng nhập của bạn vừa được cập nhật thành công và các phiên cũ đã được thu hồi.",
            "/app/profile"), ct);
    }

    private async Task HandleFailedChangePasswordAttemptAsync(Guid userId)
    {
        var (maxAttempts, windowMinutes) = GetChangePasswordLockoutSettings();
        var failKey = ChangePasswordFailKey(userId);
        var attempts = await redis.IncrementAsync(failKey, TimeSpan.FromMinutes(windowMinutes));

        if (attempts >= maxAttempts)
        {
            await redis.DeleteAsync(failKey);
            await tokenService.RevokeSessionAsync(userId);
            throw new AppException(
                $"Bạn đã nhập sai mật khẩu hiện tại quá {maxAttempts} lần. Phiên đăng nhập đã bị thu hồi, vui lòng đăng nhập lại.",
                429,
                "TOO_MANY_PASSWORD_ATTEMPTS");
        }

        throw new AppException(
            $"Mật khẩu hiện tại không chính xác. Bạn còn {maxAttempts - attempts} lần thử.",
            400,
            "WRONG_CURRENT_PASSWORD");
    }

    private (int MaxAttempts, int WindowMinutes) GetChangePasswordLockoutSettings()
    {
        var maxAttempts = Math.Max(1, configuration.GetValue("AuthSecurity:ChangePasswordMaxFailedAttempts", DefaultChangePasswordMaxFailedAttempts));
        var windowMinutes = Math.Max(1, configuration.GetValue("AuthSecurity:ChangePasswordFailWindowMinutes", DefaultChangePasswordFailWindowMinutes));
        return (maxAttempts, windowMinutes);
    }

    private static string ChangePasswordFailKey(Guid userId) => $"auth:changepwd:fail:{userId:N}";
}
