using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Application.DTOs.Listings;

/// <summary>
/// Full listing projection for the dedicated /listings/:id page. Reservation summary lines are
/// OTP-free; the pickup OTP is only exposed through the NGO reservation endpoint.
/// </summary>
public sealed record ListingDetailDto(
    Guid Id,
    string Title,
    string Description,
    FoodCategory FoodCategory,
    int TotalServings,
    int RemainingServings,
    StorageCondition StorageCondition,
    bool HygieneConfirmed,
    DateTime PreparedAtUtc,
    DateTime ExpiresAtUtc,
    string PickupAddress,
    double Latitude,
    double Longitude,
    ListingStatus Status,
    DateTime CreatedAtUtc,
    Guid DonorId,
    string DonorName,
    string? DonorPhoneNumber,
    decimal DonorHygieneScore,
    IReadOnlyList<DonorReservationDto> Reservations,
    bool HasPhoto,
    string? PhotoUrl);
