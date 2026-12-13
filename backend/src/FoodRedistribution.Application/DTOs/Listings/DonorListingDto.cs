using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Application.DTOs.Listings;

/// <summary>
/// Donor-facing listing view. Reservations intentionally omit <c>PickupOtpCode</c>; the OTP is
/// only ever returned to the owning NGO.
/// </summary>
public sealed record DonorListingDto(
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
    DateTime CreatedAtUtc,
    IReadOnlyList<DonorReservationDto> Reservations,
    bool HasPhoto,
    string? PhotoUrl);

/// <summary>Donor-visible reservation summary; never exposes <c>PickupOtpCode</c>.</summary>
public sealed record DonorReservationDto(
    Guid Id,
    Guid NgoId,
    string NgoName,
    string? DistributingAgencyName,
    int ClaimedServings,
    string AssignedVolunteerName,
    ReservationStatus Status,
    bool? FreshnessVerified,
    string? QualityRemarks,
    DateTime ClaimedAtUtc,
    DateTime? CompletedAtUtc,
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
