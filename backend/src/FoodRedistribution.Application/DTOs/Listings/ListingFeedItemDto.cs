using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Application.DTOs.Listings;

/// <summary>Live feed item returned to verified NGOs, including the caller-relative distance.</summary>
public sealed record ListingFeedItemDto(
    Guid Id,
    string Title,
    string Description,
    FoodCategory FoodCategory,
    int TotalServings,
    int RemainingServings,
    StorageCondition StorageCondition,
    DateTime PreparedAtUtc,
    DateTime ExpiresAtUtc,
    string PickupAddress,
    double Latitude,
    double Longitude,
    ListingStatus Status,
    Guid DonorId,
    string DonorName,
    decimal DonorHygieneScore,
    bool HygieneConfirmed,
    double? DistanceKm,
    bool HasPhoto,
    string? PhotoUrl);
