using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Application.DTOs.Admin;

/// <summary>
/// Read-only admin view of every surplus listing, including donor identity, the reserved
/// portion split and the reservation count needed by the "All Listings" governance screen.
/// </summary>
public sealed record AdminListingDto(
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
    decimal DonorHygieneScore,
    int ReservationCount,
    IReadOnlyList<AdminListingReservationDto> Reservations);

/// <summary>Compact reservation line embedded in <see cref="AdminListingDto"/>.</summary>
public sealed record AdminListingReservationDto(
    Guid Id,
    string NgoName,
    int ClaimedServings,
    ReservationStatus Status,
    string AssignedVolunteerName,
    DateTime ClaimedAtUtc);
