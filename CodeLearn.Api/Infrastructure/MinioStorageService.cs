using System.Collections.Concurrent;
using CodeLearn.Shared.Storage;
using Minio;
using Minio.DataModel.Args;

namespace CodeLearn.Api.Infrastructure;

public sealed class MinioStorageService(
    IMinioClient minioClient,
    IConfiguration configuration) : IStorageService
{
    private static readonly ConcurrentDictionary<string, byte> EnsuredBuckets = new(StringComparer.Ordinal);
    private static readonly SemaphoreSlim BucketInitLock = new(1, 1);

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

        await EnsureBucketExistsAsync(bucket, ct);

        await minioClient.PutObjectAsync(
            new PutObjectArgs()
                .WithBucket(bucket)
                .WithObject(objectName)
                .WithStreamData(stream)
                .WithObjectSize(size)
                .WithContentType(contentType),
            ct);

        var publicBaseUrl = configuration["MinIO:PublicBaseUrl"]?.Trim().TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(publicBaseUrl))
        {
            return $"{publicBaseUrl}/{bucket}/{objectName}";
        }

        var scheme = useSsl ? "https" : "http";
        return $"{scheme}://{endpoint}/{bucket}/{objectName}";
    }

    public Task DeleteFileByUrlAsync(string? fileUrl, CancellationToken ct = default)
        => DeleteFileByUrlInternalAsync(fileUrl, requiredObjectPrefix: null, ct);

    public Task DeleteFileByUrlAsync(string? fileUrl, string requiredObjectPrefix, CancellationToken ct = default)
        => DeleteFileByUrlInternalAsync(fileUrl, requiredObjectPrefix, ct);

    private async Task DeleteFileByUrlInternalAsync(
        string? fileUrl,
        string? requiredObjectPrefix,
        CancellationToken ct)
    {
        var bucket = configuration["MinIO:BucketName"] ?? "codelearn-media";
        var endpoint = configuration["MinIO:Endpoint"] ?? "localhost:9000";
        var publicBaseUrl = configuration["MinIO:PublicBaseUrl"];

        if (!StorageUrlHelper.TryExtractOwnedObjectName(
                fileUrl,
                bucket,
                endpoint,
                publicBaseUrl,
                requiredObjectPrefix,
                out var objectName))
        {
            return;
        }

        await minioClient.RemoveObjectAsync(
            new RemoveObjectArgs().WithBucket(bucket).WithObject(objectName), ct);
    }

    private async Task EnsureBucketExistsAsync(string bucket, CancellationToken ct)
    {
        if (EnsuredBuckets.ContainsKey(bucket))
        {
            return;
        }

        await BucketInitLock.WaitAsync(ct);
        try
        {
            if (EnsuredBuckets.ContainsKey(bucket))
            {
                return;
            }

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

            EnsuredBuckets.TryAdd(bucket, 0);
        }
        finally
        {
            BucketInitLock.Release();
        }
    }
}
