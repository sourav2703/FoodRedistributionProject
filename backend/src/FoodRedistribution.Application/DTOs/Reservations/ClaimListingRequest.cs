namespace FoodRedistribution.Application.DTOs.Reservations;

/// <summary>Payload for <c>POST /api/listings/{id}/claim</c>.</summary>
public sealed class ClaimListingRequest
{
    public int RequestedServings { get; set; }

    public string AssignedVolunteerName { get; set; } = string.Empty;
}
