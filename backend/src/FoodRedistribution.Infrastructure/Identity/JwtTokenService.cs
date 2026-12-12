using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace FoodRedistribution.Infrastructure.Identity;

/// <summary>
/// Issues HS256 access tokens and opaque, cryptographically random refresh tokens.
/// Refresh tokens are never stored in plaintext; only their SHA-256 hash is persisted.
/// </summary>
public class JwtTokenService : ITokenService
{
    private readonly string _key;
    private readonly string _issuer;
    private readonly string _audience;
    private readonly int _accessTokenMinutes;
    private readonly int _refreshTokenDays;
    private readonly IDateTimeProvider _clock;

    public JwtTokenService(IConfiguration configuration, IDateTimeProvider clock)
    {
        _key = configuration["Jwt:Key"]
            ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        _issuer = configuration["Jwt:Issuer"]
            ?? throw new InvalidOperationException("Jwt:Issuer is not configured.");
        _audience = configuration["Jwt:Audience"]
            ?? throw new InvalidOperationException("Jwt:Audience is not configured.");
        _accessTokenMinutes = ReadPositiveInt(configuration["Jwt:AccessTokenMinutes"], 15);
        _refreshTokenDays = ReadPositiveInt(configuration["Jwt:RefreshTokenDays"], 7);
        _clock = clock;

        if (Encoding.UTF8.GetByteCount(_key) < 32)
        {
            throw new InvalidOperationException("Jwt:Key must be at least 32 bytes for HS256.");
        }
    }

    public string CreateAccessToken(User user)
    {
        var now = _clock.UtcNow;
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim("role", user.Role.ToString()),
            new Claim("verificationStatus", user.VerificationStatus.ToString()),
            new Claim("isActive", user.IsActive ? "true" : "false"),
            new Claim(JwtRegisteredClaimNames.Name, user.FullName),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_key)),
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: _audience,
            claims: claims,
            notBefore: now,
            expires: now.AddMinutes(_accessTokenMinutes),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public DateTime GetAccessTokenExpiryUtc() =>
        _clock.UtcNow.AddMinutes(_accessTokenMinutes);

    public string CreateRefreshToken() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    public DateTime GetRefreshTokenExpiryUtc() =>
        _clock.UtcNow.AddDays(_refreshTokenDays);

    public string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private static int ReadPositiveInt(string? value, int fallback) =>
        int.TryParse(value, out var parsed) && parsed > 0 ? parsed : fallback;
}
