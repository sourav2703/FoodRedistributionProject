using FoodRedistribution.Domain.Common;

namespace FoodRedistribution.Domain.Entities;

/// <summary>
/// One participant's 1–5 star rating of the other party after a completed handover.
/// At most one rating per (ClaimId, FromUserId).
/// </summary>
public class HandoverRating : BaseEntity
{
    public Guid ClaimId { get; set; }
    public Guid FromUserId { get; set; }
    public Guid ToUserId { get; set; }
    public int Stars { get; set; }
    public string Tags { get; set; } = string.Empty;
    public string? Comment { get; set; }

    public Reservation Claim { get; set; } = null!;
}
