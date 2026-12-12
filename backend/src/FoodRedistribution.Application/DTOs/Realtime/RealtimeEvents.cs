using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Application.DTOs.Realtime;

/// <summary>Broadcast to the <c>VerifiedNGOs</c> group after a listing is committed.</summary>
public sealed record NewListingAvailableEvent(
    Guid ListingId,
    string Title,
    FoodCategory FoodCategory,
    int TotalServings,
    int RemainingServings,
    StorageCondition StorageCondition,
    DateTime ExpiresAtUtc,
    string PickupAddress,
    double Latitude,
    double Longitude);

/// <summary>Broadcast to NGOs and the owning donor whenever servings or status change.</summary>
public sealed record ListingUpdatedEvent(
    Guid ListingId,
    int RemainingServings,
    ListingStatus Status,
    DateTime ExpiresAtUtc);

/// <summary>Broadcast to NGOs and the owning donor after the expiry sweep commits.</summary>
public sealed record ListingExpiredEvent(
    Guid ListingId,
    DateTime ExpiredAtUtc);

/// <summary>Broadcast to admins, the donor and verified NGOs when stale food is rejected.</summary>
public sealed record QualityAlertLoggedEvent(
    Guid ReservationId,
    Guid ListingId,
    Guid DonorId,
    Guid NgoId,
    decimal HygieneScore,
    string? QualityRemarks,
    DateTime LoggedAtUtc);
