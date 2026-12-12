using FoodRedistribution.Domain.Common;
using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Domain.Entities;

public class Reservation : BaseEntity
{
    public Guid ListingId { get; set; }
    public Guid NgoId { get; set; }
    public int ClaimedServings { get; set; }
    public string AssignedVolunteerName { get; set; } = string.Empty;
    public string PickupOtpCode { get; set; } = string.Empty;
    public ReservationStatus Status { get; set; } = ReservationStatus.Reserved;
    public bool? FreshnessVerified { get; set; }
    public string? QualityRemarks { get; set; }
    public DateTime ClaimedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }

    public FoodListing Listing { get; set; } = null!;
    public User Ngo { get; set; } = null!;
}
