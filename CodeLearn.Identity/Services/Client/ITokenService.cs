using CodeLearn.Identity.Entities;

namespace CodeLearn.Identity.Services.Client;

public interface ITokenService
{
    (string Token, int ExpiresInSeconds) GenerateAccessToken(User user);
    string GenerateRefreshToken();
}
