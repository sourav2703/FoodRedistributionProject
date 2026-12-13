using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Application.DTOs.Listings;

/// <summary>
/// Anonymous, privacy-safe projection of an active surplus batch for the public Pan-India
/// explorer. Donor phone/email and every reservation OTP are deliberately excluded.
/// </summary>
public sealed record PublicListingDto(
    Guid Id,
    string Title,
    FoodCategory FoodCategory,
    ListingStatus Status,
    int TotalServings,
    int RemainingServings,
    string PickupAddress,
    double Latitude,
    double Longitude,
    DateTime ExpiresAtUtc,
    Guid DonorId,
    string DonorName,
    decimal DonorHygieneScore,
    bool HygieneConfirmed,
    double? DistanceKm,
    bool HasPhoto,
    string? PhotoUrl);
