using CodeLearn.Shared.Storage;
using Minio;
using Minio.DataModel.Args;

namespace CodeLearn.Api.Infrastructure.Storage;

public sealed class MinioStorageService(
    IMinioClient minioClient,
    IConfiguration configuration) : IStorageService
{
    public async Task<string> UploadFileAsync(
        Stream stream,
        string objectName,
        string contentType,
        long size,
        CancellationToken ct = default)
    {
        var bucket = configuration["MinIO:BucketName"] ?? "codelearn-media";
        var endpoint = configuration["MinIO:Endpoint"] ?? "localhost:9000";
        var useSsl = configuration.GetValue<bool>("MinIO:UseSSL");

        var bucketExists = await minioClient.BucketExistsAsync(
            new BucketExistsArgs().WithBucket(bucket), ct);

        if (!bucketExists)
        {
            await minioClient.MakeBucketAsync(
                new MakeBucketArgs().WithBucket(bucket), ct);

            // Cho phép đọc công khai các tệp media (avatar, thumbnail) trực tiếp từ trình duyệt.
            var policyJson = $$"""
            {
              "Version": "2012-10-17",
              "Statement": [
                {
                  "Effect": "Allow",
                  "Principal": { "AWS": ["*"] },
                  "Action": ["s3:GetObject"],
                  "Resource": ["arn:aws:s3:::{{bucket}}/*"]
                }
              ]
            }
            """;
            await minioClient.SetPolicyAsync(
                new SetPolicyArgs().WithBucket(bucket).WithPolicy(policyJson), ct);
        }

        await minioClient.PutObjectAsync(
            new PutObjectArgs()
                .WithBucket(bucket)
                .WithObject(objectName)
                .WithStreamData(stream)
                .WithObjectSize(size)
                .WithContentType(contentType),
            ct);

        var scheme = useSsl ? "https" : "http";
        return $"{scheme}://{endpoint}/{bucket}/{objectName}";
    }

    public async Task DeleteFileByUrlAsync(string? fileUrl, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(fileUrl) || !Uri.TryCreate(fileUrl, UriKind.Absolute, out var uri))
        {
            return;
        }

        var bucket = configuration["MinIO:BucketName"] ?? "codelearn-media";
        var bucketPrefix = $"/{bucket}/";
        var path = uri.AbsolutePath;
        var idx = path.IndexOf(bucketPrefix, StringComparison.Ordinal);
        if (idx < 0)
        {
            return;
        }

        var objectName = Uri.UnescapeDataString(path[(idx + bucketPrefix.Length)..]);
        if (string.IsNullOrWhiteSpace(objectName))
        {
            return;
        }

        await minioClient.RemoveObjectAsync(
            new RemoveObjectArgs().WithBucket(bucket).WithObject(objectName), ct);
    }
}
