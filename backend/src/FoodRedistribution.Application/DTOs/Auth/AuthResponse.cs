namespace FoodRedistribution.Application.DTOs.Auth;

/// <summary>Access + rotating refresh token pair returned by login, refresh and register flows.</summary>
public sealed record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc,
    UserProfileDto User);
