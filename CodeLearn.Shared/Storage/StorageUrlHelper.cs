namespace CodeLearn.Shared.Storage;

public static class StorageUrlHelper
{
    /// <summary>
    /// Extracts a validated storage object key only when the URL targets the configured storage host,
    /// matches the expected bucket prefix, contains no traversal sequences, and satisfies any ownership prefix.
    /// </summary>
    public static bool TryExtractOwnedObjectName(
        string? fileUrl,
        string bucket,
        string? endpoint,
        string? publicBaseUrl,
        string? requiredObjectPrefix,
        out string objectName)
    {
        objectName = string.Empty;

        if (string.IsNullOrWhiteSpace(fileUrl) || string.IsNullOrWhiteSpace(bucket))
        {
            return false;
        }

        if (!Uri.TryCreate(fileUrl.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        if (!MatchesAllowedAuthority(uri, endpoint, publicBaseUrl))
        {
            return false;
        }

        var bucketPrefix = $"/{bucket}/";
        var path = uri.AbsolutePath;
        if (!path.StartsWith(bucketPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var candidate = Uri.UnescapeDataString(path[bucketPrefix.Length..]);
        if (string.IsNullOrWhiteSpace(candidate) ||
            candidate.StartsWith('/') ||
            candidate.Contains('\\') ||
            candidate.Contains("..", StringComparison.Ordinal) ||
            candidate.Any(char.IsControl))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(requiredObjectPrefix) &&
            !candidate.StartsWith(requiredObjectPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        objectName = candidate;
        return true;
    }

    private static bool MatchesAllowedAuthority(Uri targetUri, string? endpoint, string? publicBaseUrl)
    {
        return MatchesSingleAuthority(targetUri, endpoint) ||
               MatchesSingleAuthority(targetUri, publicBaseUrl);
    }

    private static bool MatchesSingleAuthority(Uri targetUri, string? configuredEndpoint)
    {
        if (string.IsNullOrWhiteSpace(configuredEndpoint))
        {
            return false;
        }

        var normalized = configuredEndpoint.Trim();
        if (!normalized.Contains("://", StringComparison.Ordinal))
        {
            normalized = $"http://{normalized}";
        }

        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var endpointUri))
        {
            return false;
        }

        return string.Equals(targetUri.Host, endpointUri.Host, StringComparison.OrdinalIgnoreCase) &&
               targetUri.Port == endpointUri.Port;
    }
}
