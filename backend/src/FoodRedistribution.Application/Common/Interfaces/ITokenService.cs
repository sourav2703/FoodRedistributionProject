using FoodRedistribution.Domain.Entities;

namespace FoodRedistribution.Application.Common.Interfaces;

public interface ITokenService
{
    /// <summary>Creates a short-lived HS256 access token carrying role and verification claims.</summary>
    string CreateAccessToken(User user);

    /// <summary>Creates an opaque 256-bit refresh token; store only the SHA-256 hash.</summary>
    string CreateRefreshToken();

    /// <summary>SHA-256 (hex) hash of a refresh token, suitable for at-rest storage.</summary>
    string HashRefreshToken(string token);
}
