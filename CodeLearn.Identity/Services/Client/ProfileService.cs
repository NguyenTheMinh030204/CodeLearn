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

    private static readonly Dictionary<string, string> AllowedExtensionsContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp"
    };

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

        string? validatedAvatarUrl = null;
        if (!string.IsNullOrWhiteSpace(request.AvatarUrl))
        {
            var trimmedUrl = request.AvatarUrl.Trim();
            if (!Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new AppException("AvatarUrl phải là URL http hoặc https hợp lệ.", 400, "VALIDATION_ERROR");
            }
            validatedAvatarUrl = trimmedUrl;
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy người dùng.", "USER_NOT_FOUND");

        user.FullName = fullName;
        user.PhoneNumber = phoneNumber;
        user.Gender = string.IsNullOrWhiteSpace(request.Gender) ? null : request.Gender.Trim();
        user.DateOfBirth = request.DateOfBirth;
        user.Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();

        if (request.AvatarUrl is not null)
        {
            user.AvatarUrl = validatedAvatarUrl;
        }

        await db.SaveChangesAsync(ct);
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
        if (fileSize <= 0 || fileSize > MaxAvatarSizeBytes)
        {
            throw new AppException("Ảnh đại diện phải nhỏ hơn hoặc bằng 2MB.", 400, "INVALID_FILE_SIZE");
        }

        var ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (!AllowedExtensionsContentTypes.TryGetValue(ext, out var canonicalContentType))
        {
            throw new AppException("Chỉ hỗ trợ định dạng ảnh .jpg, .jpeg, .png hoặc .webp.", 400, "INVALID_FILE_TYPE");
        }

        // Kiểm tra magic bytes thực tế để chặn tệp giả mạo đuôi ảnh (ví dụ HTML/SVG đổi tên thành .png).
        if (!fileStream.CanSeek)
        {
            throw new AppException("Luồng tệp tải lên không hợp lệ.", 400, "INVALID_FILE_TYPE");
        }

        var headerBuf = new byte[12];
        var readLen = await fileStream.ReadAsync(headerBuf, 0, headerBuf.Length, ct);
        fileStream.Position = 0;

        if (!IsValidImageSignature(headerBuf, readLen, ext))
        {
            throw new AppException("Nội dung tệp không khớp định dạng ảnh hợp lệ.", 400, "INVALID_FILE_TYPE");
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy người dùng.", "USER_NOT_FOUND");

        var oldAvatarUrl = user.AvatarUrl;
        var objectName = $"avatars/{user.Id:N}-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}{ext}";
        var url = await storageService.UploadFileAsync(fileStream, objectName, canonicalContentType, fileSize, ct);

        user.AvatarUrl = url;
        await db.SaveChangesAsync(ct);

        if (!string.IsNullOrWhiteSpace(oldAvatarUrl) && oldAvatarUrl != url)
        {
            try
            {
                await storageService.DeleteFileByUrlAsync(oldAvatarUrl, ct);
            }
            catch
            {
                // Bỏ qua lỗi xóa tệp cũ để không làm hỏng kết quả cập nhật đã lưu DB.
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

    private static bool IsValidImageSignature(byte[] header, int length, string ext)
    {
        return ext switch
        {
            ".jpg" or ".jpeg" => length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => length >= 8 &&
                      header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                      header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,
            ".webp" => length >= 12 &&
                       header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
                       header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50,
            _ => false
        };
    }
}
