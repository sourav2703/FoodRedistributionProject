using FoodRedistribution.Domain.Common;
using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Domain.Entities;

public class User : BaseEntity
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string? Address { get; set; }
    public UserRole Role { get; set; }
    public VerificationStatus VerificationStatus { get; set; } = VerificationStatus.Pending;

    // FoodDonor fields
    public string? FssaiLicenseNumber { get; set; }
    public string? TradeOrGstNumber { get; set; }

    // VerifiedNGO fields
    public string? NgoRegistrationNumber { get; set; }
    public string? DistributingAgencyName { get; set; }
    public int? MaxServingCapacity { get; set; }

    public decimal HygieneScore { get; set; } = 100m;
    public bool IsActive { get; set; } = true;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    // Admin review
    public string? RejectionReason { get; set; }
    public Guid? ReviewedByAdminId { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }

    public ICollection<VerificationDocument> VerificationDocuments { get; set; } = new List<VerificationDocument>();
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
}
