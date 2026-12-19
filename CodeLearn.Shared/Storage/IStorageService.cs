namespace CodeLearn.Shared.Storage;

public interface IStorageService
{
    Task<string> UploadFileAsync(
        Stream stream,
        string objectName,
        string contentType,
        long size,
        CancellationToken ct = default);

    Task DeleteFileByUrlAsync(string? fileUrl, CancellationToken ct = default);

    Task DeleteFileByUrlAsync(string? fileUrl, string requiredObjectPrefix, CancellationToken ct = default);
}
