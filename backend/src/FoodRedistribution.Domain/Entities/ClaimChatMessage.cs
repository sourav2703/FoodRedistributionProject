using FoodRedistribution.Domain.Common;

namespace FoodRedistribution.Domain.Entities;

/// <summary>A donor↔NGO chat line attached to a capacity claim (Reservation).</summary>
public class ClaimChatMessage : BaseEntity
{
    public Guid ClaimId { get; set; }
    public Guid SenderUserId { get; set; }
    public string SenderName { get; set; } = string.Empty;
    public string SenderRole { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public DateTime SentAtUtc { get; set; }

    public Reservation Claim { get; set; } = null!;
}
