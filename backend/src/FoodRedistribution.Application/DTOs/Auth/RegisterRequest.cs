using FoodRedistribution.Domain.Enums;
using Microsoft.AspNetCore.Http;

namespace FoodRedistribution.Application.DTOs.Auth;

/// <summary>Multipart registration payload for a FoodDonor or VerifiedNGO.</summary>
public class RegisterRequest
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;

    /// <summary>Six-digit code emailed by /api/auth/request-register-otp.</summary>
    public string EmailOtpCode { get; set; } = string.Empty;
    public UserRole Role { get; set; }

    // FoodDonor
    public string? FssaiLicenseNumber { get; set; }
    public string? TradeOrGstNumber { get; set; }

    // VerifiedNGO
    public string? NgoRegistrationNumber { get; set; }
    public string? DistributingAgencyName { get; set; }
    public int? MaxServingCapacity { get; set; }

    // Optional map coordinates
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    /// <summary>One to three KYC proof files (PDF/JPEG/PNG, max 5 MB each).</summary>
    public List<IFormFile> Documents { get; set; } = new();
}
