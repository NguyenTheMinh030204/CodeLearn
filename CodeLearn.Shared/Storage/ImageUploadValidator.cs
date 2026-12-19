using CodeLearn.Shared.Exceptions;

namespace CodeLearn.Shared.Storage;

public sealed record ValidatedImageFile(string Extension, string CanonicalContentType);

public static class ImageUploadValidator
{
    private static readonly Dictionary<string, string> AllowedExtensionsContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp"
    };

    /// <summary>
    /// Validates image size, file extension, and magic-byte header signature,
    /// returning the canonical extension and MIME type without trusting client Content-Type.
    /// </summary>
    public static async Task<ValidatedImageFile> ValidateAsync(
        Stream fileStream,
        string? fileName,
        long fileSizeBytes,
        long maxSizeBytes,
        string sizeErrorMessage,
        string sizeErrorCode = "INVALID_FILE_SIZE",
        string typeErrorCode = "INVALID_FILE_TYPE",
        CancellationToken ct = default)
    {
        if (fileSizeBytes <= 0 || fileSizeBytes > maxSizeBytes)
        {
            throw new AppException(sizeErrorMessage, 400, sizeErrorCode);
        }

        var ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (!AllowedExtensionsContentTypes.TryGetValue(ext, out var canonicalContentType))
        {
            throw new AppException("Chỉ hỗ trợ định dạng ảnh .jpg, .jpeg, .png hoặc .webp.", 400, typeErrorCode);
        }

        if (!fileStream.CanSeek)
        {
            throw new AppException("Luồng tệp tải lên không hợp lệ.", 400, typeErrorCode);
        }

        var headerBuf = new byte[12];
        var readLen = await fileStream.ReadAsync(headerBuf, 0, headerBuf.Length, ct);
        fileStream.Position = 0;

        if (!IsValidImageSignature(headerBuf, readLen, ext))
        {
            throw new AppException("Nội dung tệp không khớp định dạng ảnh hợp lệ.", 400, typeErrorCode);
        }

        return new ValidatedImageFile(ext, canonicalContentType);
    }

    public static bool IsValidImageSignature(ReadOnlySpan<byte> header, int length, string extension)
    {
        return extension.ToLowerInvariant() switch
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
