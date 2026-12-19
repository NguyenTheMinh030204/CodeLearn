using CodeLearn.Identity.Entities;

namespace CodeLearn.Identity.Services.Client;

public interface ITokenService
{
    (string Token, int ExpiresInSeconds) GenerateAccessToken(User user, string sessionId);
    string GenerateRefreshToken();
    string HashToken(string rawToken);
    string RefreshKey(string tokenHash);
    string RotatedRefreshKey(string tokenHash);
    Task StoreSessionAsync(User user, string sessionId, string refreshToken, TimeSpan ttl);
    Task<bool> IsSessionValidAsync(Guid userId, string sessionId);
    Task RevokeSessionAsync(Guid userId, string? refreshToken = null);
}
