namespace FoodRedistribution.Application.DTOs.Auth;

/// <summary>Editable profile fields. Coordinates must be supplied together.</summary>
public sealed class UpdateProfileRequest
{
    public string PhoneNumber { get; set; } = string.Empty;
    public string? Address { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    // VerifiedNGO only
    public string? DistributingAgencyName { get; set; }
    public int? MaxServingCapacity { get; set; }
}

/// <summary>
/// Changing a password revokes every active refresh token except the one supplied here, so the
/// device that performed the change stays signed in.
/// </summary>
public sealed class ChangePasswordRequest
{
    public string CurrentPassword { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
    public string? RefreshToken { get; set; }
}

public sealed class RequestLoginOtpRequest
{
    public string Email { get; set; } = string.Empty;
}

public sealed class VerifyLoginOtpRequest
{
    public string Email { get; set; } = string.Empty;
    public string OtpCode { get; set; } = string.Empty;
}

public sealed class ForgotPasswordRequest
{
    public string Email { get; set; } = string.Empty;
}

public sealed class ResetPasswordRequest
{
    public string Email { get; set; } = string.Empty;
    public string OtpCode { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}

/// <summary>
/// Result of dispatching an email OTP. <paramref name="DevOtpPreview"/> is populated in
/// Development/Testing only so the local demo and viva can proceed without paid SMS/SMTP.
/// </summary>
public sealed record OtpDispatchResponse(
    bool Sent,
    string? DevOtpPreview,
    DateTime ExpiresAtUtc);
