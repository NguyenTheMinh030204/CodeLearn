using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CodeLearn.Identity.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace CodeLearn.Identity.Services.Client;

public sealed class TokenService(IConfiguration configuration) : ITokenService
{
    public (string Token, int ExpiresInSeconds) GenerateAccessToken(User user)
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
            new("code", user.Code)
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
}
