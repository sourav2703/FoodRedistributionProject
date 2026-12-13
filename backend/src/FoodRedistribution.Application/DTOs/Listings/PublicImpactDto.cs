namespace FoodRedistribution.Application.DTOs.Listings;

/// <summary>Anonymous environmental-impact counters for the Public Home page.</summary>
public sealed record PublicImpactDto(
    int TotalServingsRescued,
    double FoodSavedKg,
    double Co2PreventedKg,
    int ActiveBatchesCount,
    int VerifiedPartnersCount);
