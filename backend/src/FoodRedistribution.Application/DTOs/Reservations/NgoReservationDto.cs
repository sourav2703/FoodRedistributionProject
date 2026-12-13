using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Application.DTOs.Reservations;

/// <summary>
/// NGO-facing reservation view. This is the only DTO allowed to expose <c>PickupOtpCode</c>.
/// <c>ListingExpiresAtUtc</c> doubles as the pickup countdown deadline.
/// </summary>
public sealed record NgoReservationDto(
    Guid Id,
    Guid ListingId,
    string ListingTitle,
    int ClaimedServings,
    string AssignedVolunteerName,
    string PickupOtpCode,
    ReservationStatus Status,
    bool? FreshnessVerified,
    string? QualityRemarks,
    DateTime ClaimedAtUtc,
    DateTime? CompletedAtUtc,
    DateTime ListingExpiresAtUtc,
    string PickupAddress,
    double Latitude,
    double Longitude,
    Guid DonorId,
    string DonorName,
    string DonorPhoneNumber,
    string? DistributingAgencyName,
    string ListingDescription,
    FoodCategory ListingFoodCategory,
    StorageCondition ListingStorageCondition,
    DateTime ListingPreparedAtUtc,
    int ListingTotalServings,
    int ListingRemainingServings,
    bool ListingHygieneConfirmed,
    decimal DonorHygieneScore,
    string? VolunteerName,
    string? VolunteerPhone,
    string? VolunteerVehicleNo,
    DateTime? VolunteerAssignedAtUtc,
    DateTime? OnTheWayAtUtc,
    DateTime? PickedUpAtUtc,
    string? PickupProofPhotoUrl,
    double? LastKnownLat,
    double? LastKnownLng,
    DateTime? LocationUpdatedAtUtc);
