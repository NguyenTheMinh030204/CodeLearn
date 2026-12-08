using CodeLearn.Identity.DTOs.Client;

namespace CodeLearn.Identity.Services.Client;

public interface IProfileService
{
    Task<UserDto> GetMeAsync(Guid userId, CancellationToken ct = default);
    Task<UserDto> UpdateMeAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct = default);
    Task<UploadAvatarResponse> UploadAvatarAsync(
        Guid userId,
        Stream fileStream,
        string fileName,
        string contentType,
        long fileSize,
        CancellationToken ct = default);
    Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct = default);
}
