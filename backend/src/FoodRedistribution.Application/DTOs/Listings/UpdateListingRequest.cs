using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Application.DTOs.Listings;

/// <summary>Payload for <c>PUT /api/listings/{id}</c> on a fully unclaimed batch.</summary>
public sealed class UpdateListingRequest
{
    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public FoodCategory FoodCategory { get; set; }

    public int TotalServings { get; set; }

    public StorageCondition StorageCondition { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public string PickupAddress { get; set; } = string.Empty;

    public double Latitude { get; set; }

    public double Longitude { get; set; }
}
