using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CodeLearn.Identity.Entities;
using CodeLearn.Shared.Caching;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace CodeLearn.Identity.Services.Client;

public sealed class TokenService(
    IConfiguration configuration,
    IRedisCacheService redis) : ITokenService
{
    public string SessionKey(Guid userId) => $"session:{userId}";
    public string RefreshKey(string tokenHash) => $"refresh:{tokenHash}";
    public string RotatedRefreshKey(string tokenHash) => $"refresh:rotated:{tokenHash}";

    public (string Token, int ExpiresInSeconds) GenerateAccessToken(User user, string sessionId)
    {
        var issuer = configuration["Jwt:Issuer"] ?? "CodeLearn.Api";
        var audience = configuration["Jwt:Audience"] ?? "CodeLearn.Client";
        var secretKey = configuration["Jwt:SecretKey"]
            ?? throw new InvalidOperationException("Thiếu cấu hình Jwt:SecretKey.");
        var expirationMinutes = configuration.GetValue("Jwt:AccessTokenExpirationMinutes", 30);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Role, user.Role),
            new("code", user.Code),
            new("sid", sessionId)
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expiresAt = DateTime.UtcNow.AddMinutes(expirationMinutes);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), expirationMinutes * 60);
    }

    public string GenerateRefreshToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(64);
        return Convert.ToBase64String(bytes)
            .Replace("+", "-")
            .Replace("/", "_")
            .TrimEnd('=');
    }

    public string HashToken(string rawToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

    public async Task StoreSessionAsync(User user, string sessionId, string refreshToken, TimeSpan ttl)
    {
        // Xóa refresh token của phiên cũ (nếu có) để tránh rác trên Redis khi đăng nhập đè.
        await DeleteTrackedRefreshTokenAsync(user.Id);

        var tokenHash = HashToken(refreshToken);
        var sessionPayload = JsonSerializer.Serialize(new
        {
            userId = user.Id,
            sessionId,
            refreshTokenHash = tokenHash,
            code = user.Code,
            email = user.Email,
            role = user.Role,
            fullName = user.FullName,
            loginAt = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7))
        });

        await redis.SetAsync(SessionKey(user.Id), sessionPayload, ttl);
        await redis.SetAsync(RefreshKey(tokenHash), $"{user.Id}|{sessionId}", ttl);
    }

    public async Task<bool> IsSessionValidAsync(Guid userId, string sessionId)
    {
        var raw = await redis.GetAsync(SessionKey(userId));
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(raw);
            return doc.RootElement.TryGetProperty("sessionId", out var prop) &&
                   string.Equals(prop.GetString(), sessionId, StringComparison.Ordinal);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public async Task RevokeSessionAsync(Guid userId, string? refreshToken = null)
    {
        await DeleteTrackedRefreshTokenAsync(userId);
        await redis.DeleteAsync(SessionKey(userId));

        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            var tokenHash = HashToken(refreshToken);
            var rawValue = await redis.GetAsync(RefreshKey(tokenHash));
            if (!string.IsNullOrWhiteSpace(rawValue))
            {
                var parts = rawValue.Split('|');
                if (parts.Length == 2 && Guid.TryParse(parts[0], out var tokenUserId) && tokenUserId == userId)
                {
                    await redis.DeleteAsync(RefreshKey(tokenHash));
                }
            }
        }
    }

    private async Task DeleteTrackedRefreshTokenAsync(Guid userId)
    {
        var raw = await redis.GetAsync(SessionKey(userId));
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("refreshTokenHash", out var prop))
            {
                var oldHash = prop.GetString();
                if (!string.IsNullOrWhiteSpace(oldHash))
                {
                    await redis.DeleteAsync(RefreshKey(oldHash));
                }
            }
        }
        catch (JsonException)
        {
            // Bỏ qua nếu payload cũ không hợp lệ.
        }
    }
}
