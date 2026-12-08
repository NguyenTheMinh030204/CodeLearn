using CodeLearn.Identity.Data;
using CodeLearn.Identity.DTOs.Client;
using CodeLearn.Identity.Entities;
using CodeLearn.Shared.Exceptions;
using CodeLearn.Shared.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Identity.Services.Client;

public sealed class ProfileService(
    IIdentityDbContext db,
    IPasswordHasher<User> passwordHasher,
    IStorageService storageService) : IProfileService
{
    private const long MaxAvatarSizeBytes = 2 * 1024 * 1024;
    private static readonly HashSet<string> AllowedExtensions = [".jpg", ".jpeg", ".png", ".webp"];
    private static readonly HashSet<string> AllowedGenders = ["Male", "Female", "Other"];

    public async Task<UserDto> GetMeAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy người dùng.", "USER_NOT_FOUND");

        return user.ToDto();
    }

    public async Task<UserDto> UpdateMeAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.FullName))
        {
            throw new AppException("Họ tên không được để trống.", 400, "VALIDATION_ERROR");
        }

        if (!string.IsNullOrWhiteSpace(request.Gender) && !AllowedGenders.Contains(request.Gender))
        {
            throw new AppException("Giới tính phải thuộc giá trị Male, Female hoặc Other.", 400, "VALIDATION_ERROR");
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy người dùng.", "USER_NOT_FOUND");

        user.FullName = request.FullName.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
        user.Gender = string.IsNullOrWhiteSpace(request.Gender) ? null : request.Gender.Trim();
        user.DateOfBirth = request.DateOfBirth;
        user.Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();

        if (request.AvatarUrl is not null)
        {
            user.AvatarUrl = string.IsNullOrWhiteSpace(request.AvatarUrl) ? null : request.AvatarUrl.Trim();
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

        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext))
        {
            throw new AppException("Chỉ hỗ trợ định dạng ảnh .jpg, .jpeg, .png hoặc .webp.", 400, "INVALID_FILE_TYPE");
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy người dùng.", "USER_NOT_FOUND");

        var objectName = $"avatars/{user.Id:N}-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}{ext}";
        var url = await storageService.UploadFileAsync(fileStream, objectName, contentType, fileSize, ct);

        user.AvatarUrl = url;
        await db.SaveChangesAsync(ct);

        return new UploadAvatarResponse(url);
    }

    public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 6)
        {
            throw new AppException("Mật khẩu mới phải có ít nhất 6 ký tự.", 400, "VALIDATION_ERROR");
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("Không tìm thấy người dùng.", "USER_NOT_FOUND");

        var check = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword);
        if (check == PasswordVerificationResult.Failed)
        {
            throw new AppException("Mật khẩu hiện tại không chính xác.", 400, "WRONG_CURRENT_PASSWORD");
        }

        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        await db.SaveChangesAsync(ct);
    }
}
