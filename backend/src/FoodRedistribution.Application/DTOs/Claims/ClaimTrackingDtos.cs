using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Application.DTOs.Claims;

/// <summary>Assign/update the volunteer handling a claim.</summary>
public sealed class AssignVolunteerRequest
{
    public string VolunteerName { get; set; } = string.Empty;
    public string? VolunteerPhone { get; set; }
    public string? VolunteerVehicleNo { get; set; }
}

/// <summary>Multipart body for a pickup-proof photo.</summary>
public sealed class UploadPickupProofRequest
{
    public Microsoft.AspNetCore.Http.IFormFile? File { get; set; }
}

/// <summary>One donor↔NGO chat line, shared by REST history and SignalR broadcasts.</summary>
public sealed record ClaimMessageDto(
    Guid Id,
    Guid ClaimId,
    Guid SenderUserId,
    string SenderName,
    string SenderRole,
    string Message,
    DateTime SentAtUtc);

/// <summary>Rating payload submitted once per participant after pickup.</summary>
public sealed class SubmitClaimRatingRequest
{
    public int Stars { get; set; }
    public List<string> Tags { get; set; } = new();
    public string? Comment { get; set; }
}

/// <summary>Persisted rating returned to the submitting participant.</summary>
public sealed record ClaimRatingDto(
    Guid Id,
    Guid ClaimId,
    Guid FromUserId,
    Guid ToUserId,
    int Stars,
    string Tags,
    string? Comment,
    DateTime CreatedAtUtc);

/// <summary>Aggregate trust score shown on donor/NGO profiles.</summary>
public sealed record UserRatingSummaryDto(
    double AverageRating,
    int TotalRatings,
    IReadOnlyList<string> TopTags);

/// <summary>Broadcast whenever the volunteer/timeline state of a claim changes.</summary>
public sealed record ClaimStatusUpdatedEvent(
    Guid ClaimId,
    Guid ListingId,
    ReservationStatus Status,
    string? VolunteerName,
    string? VolunteerPhone,
    string? VolunteerVehicleNo,
    DateTime? VolunteerAssignedAtUtc,
    DateTime? OnTheWayAtUtc,
    DateTime? PickedUpAtUtc,
    string? PickupProofPhotoUrl);

/// <summary>Live volunteer GPS ping routed to the claim's SignalR group.</summary>
public sealed record VolunteerLocationUpdatedEvent(
    Guid ClaimId,
    double Latitude,
    double Longitude,
    DateTime UpdatedAtUtc);
