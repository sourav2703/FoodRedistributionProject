using FoodRedistribution.Application.Common.Auditing;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Claims;
using FoodRedistribution.Application.DTOs.Reservations;
using FoodRedistribution.Application.Features.Listings;
using FoodRedistribution.Application.Features.Reservations;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Application.Features.Claims;

/// <summary>
/// Swiggy/Zomato-style live claim workflow: volunteer assignment, en-route timeline, pickup
/// proof, donor↔NGO chat history, post-pickup ratings and public trust summaries.
/// </summary>
public class ClaimTrackingService
{
    private readonly IApplicationDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly IRealTimeNotifier _notifier;
    private readonly IPickupProofStorage _proofStorage;

    public ClaimTrackingService(
        IApplicationDbContext db,
        IDateTimeProvider clock,
        IRealTimeNotifier notifier,
        IPickupProofStorage proofStorage)
    {
        _db = db;
        _clock = clock;
        _notifier = notifier;
        _proofStorage = proofStorage;
    }

    public async Task<NgoReservationDto> AssignVolunteerAsync(
        Guid claimId,
        Guid ngoId,
        AssignVolunteerRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var ngo = await ListingService.RequireApprovedActiveAsync(
            _db,
            ngoId,
            UserRole.VerifiedNGO,
            cancellationToken);

        var reservation = await LoadClaimAsync(claimId, cancellationToken);

        EnsureNgoOwner(reservation, ngo.Id);

        if (reservation.Status != ReservationStatus.Reserved)
        {
            throw new ConflictException("Volunteers can only be assigned to an active claim.")
            {
                Code = "CLAIM_NOT_ACTIVE"
            };
        }

        var volunteerName = (request.VolunteerName ?? string.Empty).Trim();
        var volunteerPhone = string.IsNullOrWhiteSpace(request.VolunteerPhone)
            ? null
            : request.VolunteerPhone.Trim();
        var vehicleNo = string.IsNullOrWhiteSpace(request.VolunteerVehicleNo)
            ? null
            : request.VolunteerVehicleNo.Trim();

        if (volunteerName.Length is < 1 or > 150)
        {
            throw new DomainException("Volunteer name must be 1 to 150 characters.")
            {
                Code = "INVALID_VOLUNTEER_NAME"
            };
        }

        if (volunteerPhone is { Length: > 20 })
        {
            throw new DomainException("Volunteer phone must be 20 characters or fewer.")
            {
                Code = "INVALID_VOLUNTEER_PHONE"
            };
        }

        if (vehicleNo is { Length: > 30 })
        {
            throw new DomainException("Vehicle number must be 30 characters or fewer.")
            {
                Code = "INVALID_VEHICLE_NUMBER"
            };
        }

        var now = _clock.UtcNow;
        reservation.VolunteerName = volunteerName;
        reservation.AssignedVolunteerName = volunteerName;
        reservation.VolunteerPhone = volunteerPhone;
        reservation.VolunteerVehicleNo = vehicleNo;
        reservation.VolunteerAssignedAtUtc = now;
        reservation.UpdatedAtUtc = now;

        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: ngo.Id,
            actorRole: ngo.Role.ToString(),
            action: "VolunteerAssigned",
            entityType: nameof(Reservation),
            entityId: reservation.Id,
            details: new { volunteerName, volunteerPhone, vehicleNo },
            ipAddress: ipAddress,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);
        await NotifyStatusAsync(reservation, cancellationToken);

        return ReservationService.MapNgoReservation(reservation, reservation.Listing, ngo);
    }

    public async Task<NgoReservationDto> MarkOnTheWayAsync(
        Guid claimId,
        Guid ngoId,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var ngo = await ListingService.RequireApprovedActiveAsync(
            _db,
            ngoId,
            UserRole.VerifiedNGO,
            cancellationToken);

        var reservation = await LoadClaimAsync(claimId, cancellationToken);
        EnsureNgoOwner(reservation, ngo.Id);

        if (reservation.Status != ReservationStatus.Reserved)
        {
            throw new ConflictException("Only an active claim can be marked on the way.")
            {
                Code = "CLAIM_NOT_ACTIVE"
            };
        }

        var now = _clock.UtcNow;
        reservation.OnTheWayAtUtc = now;
        reservation.UpdatedAtUtc = now;

        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: ngo.Id,
            actorRole: ngo.Role.ToString(),
            action: "VolunteerOnTheWay",
            entityType: nameof(Reservation),
            entityId: reservation.Id,
            details: new { onTheWayAtUtc = now },
            ipAddress: ipAddress,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);
        await NotifyStatusAsync(reservation, cancellationToken);

        return ReservationService.MapNgoReservation(reservation, reservation.Listing, ngo);
    }

    public async Task<NgoReservationDto> UploadPickupProofAsync(
        Guid claimId,
        Guid ngoId,
        string originalFileName,
        string contentType,
        Stream content,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var ngo = await ListingService.RequireApprovedActiveAsync(
            _db,
            ngoId,
            UserRole.VerifiedNGO,
            cancellationToken);

        var reservation = await LoadClaimAsync(claimId, cancellationToken);
        EnsureNgoOwner(reservation, ngo.Id);

        if (reservation.Status is not (ReservationStatus.Reserved or ReservationStatus.PickedUp))
        {
            throw new ConflictException("Pickup proof can only be added to an active or picked-up claim.")
            {
                Code = "CLAIM_NOT_ACTIVE"
            };
        }

        var photoUrl = await _proofStorage.SaveAsync(
            originalFileName,
            contentType,
            content,
            cancellationToken);

        var now = _clock.UtcNow;
        reservation.PickupProofPhotoUrl = photoUrl;
        reservation.UpdatedAtUtc = now;

        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: ngo.Id,
            actorRole: ngo.Role.ToString(),
            action: "PickupProofUploaded",
            entityType: nameof(Reservation),
            entityId: reservation.Id,
            details: new { pickupProofPhotoUrl = photoUrl },
            ipAddress: ipAddress,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);
        await NotifyStatusAsync(reservation, cancellationToken);

        return ReservationService.MapNgoReservation(reservation, reservation.Listing, ngo);
    }

    public async Task<IReadOnlyList<ClaimMessageDto>> GetMessagesAsync(
        Guid claimId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var reservation = await LoadClaimAsync(claimId, cancellationToken);
        EnsureParticipant(reservation, userId);

        var messages = await _db.ClaimChatMessages
            .AsNoTracking()
            .Where(message => message.ClaimId == claimId)
            .OrderBy(message => message.SentAtUtc)
            .ThenBy(message => message.Id)
            .ToListAsync(cancellationToken);

        return messages.Select(MapMessage).ToList();
    }

    public async Task<ClaimRatingDto> SubmitRatingAsync(
        Guid claimId,
        Guid userId,
        SubmitClaimRatingRequest request,
        CancellationToken cancellationToken = default)
    {
        var reservation = await LoadClaimAsync(claimId, cancellationToken);

        var isDonor = reservation.Listing.DonorId == userId;
        var isNgo = reservation.NgoId == userId;

        if (!isDonor && !isNgo)
        {
            throw new ForbiddenAccessException("Only the donor or NGO on this claim may rate it.")
            {
                Code = "NOT_CLAIM_PARTICIPANT"
            };
        }

        if (reservation.Status != ReservationStatus.PickedUp)
        {
            throw new ConflictException("Ratings open after the pickup is verified.")
            {
                Code = "RATING_NOT_OPEN"
            };
        }

        if (request.Stars is < 1 or > 5)
        {
            throw new DomainException("Stars must be between 1 and 5.")
            {
                Code = "INVALID_RATING_STARS"
            };
        }

        var alreadyRated = await _db.HandoverRatings
            .AnyAsync(
                rating => rating.ClaimId == claimId && rating.FromUserId == userId,
                cancellationToken);

        if (alreadyRated)
        {
            throw new ConflictException("You have already rated this handover.")
            {
                Code = "RATING_ALREADY_SUBMITTED"
            };
        }

        var tags = (request.Tags ?? new List<string>())
            .Select(tag => (tag ?? string.Empty).Trim())
            .Where(tag => tag.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToList();

        var tagText = string.Join(", ", tags);

        if (tagText.Length > 300)
        {
            throw new DomainException("Choose fewer rating tags.")
            {
                Code = "RATING_TAGS_TOO_LONG"
            };
        }

        var comment = string.IsNullOrWhiteSpace(request.Comment)
            ? null
            : request.Comment.Trim();

        if (comment is { Length: > 1000 })
        {
            throw new DomainException("Rating comment must be 1000 characters or fewer.")
            {
                Code = "RATING_COMMENT_TOO_LONG"
            };
        }

        var now = _clock.UtcNow;
        var rating = new HandoverRating
        {
            ClaimId = claimId,
            FromUserId = userId,
            ToUserId = isDonor ? reservation.NgoId : reservation.Listing.DonorId,
            Stars = request.Stars,
            Tags = tagText,
            Comment = comment,
            CreatedAtUtc = now
        };

        _db.HandoverRatings.Add(rating);

        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: userId,
            actorRole: isDonor ? UserRole.FoodDonor.ToString() : UserRole.VerifiedNGO.ToString(),
            action: "HandoverRatingSubmitted",
            entityType: nameof(Reservation),
            entityId: reservation.Id,
            details: new { stars = request.Stars, tags = tagText },
            ipAddress: null,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);

        return new ClaimRatingDto(
            rating.Id,
            rating.ClaimId,
            rating.FromUserId,
            rating.ToUserId,
            rating.Stars,
            rating.Tags,
            rating.Comment,
            rating.CreatedAtUtc);
    }

    public async Task<UserRatingSummaryDto> GetRatingSummaryAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var ratings = await _db.HandoverRatings
            .AsNoTracking()
            .Where(rating => rating.ToUserId == userId)
            .Select(rating => new { rating.Stars, rating.Tags })
            .ToListAsync(cancellationToken);

        if (ratings.Count == 0)
        {
            return new UserRatingSummaryDto(0, 0, Array.Empty<string>());
        }

        var average = Math.Round(ratings.Average(rating => rating.Stars), 2);

        var topTags = ratings
            .SelectMany(rating => (rating.Tags ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .GroupBy(tag => tag, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .Select(group => group.Key)
            .ToList();

        return new UserRatingSummaryDto(average, ratings.Count, topTags);
    }

    private async Task<Reservation> LoadClaimAsync(
        Guid claimId,
        CancellationToken cancellationToken) =>
        await _db.Reservations
            .Include(reservation => reservation.Listing)
            .ThenInclude(listing => listing.Donor)
            .Include(reservation => reservation.Ngo)
            .SingleOrDefaultAsync(reservation => reservation.Id == claimId, cancellationToken)
        ?? throw new NotFoundException("Claim", claimId);

    private static void EnsureNgoOwner(Reservation reservation, Guid ngoId)
    {
        if (reservation.NgoId != ngoId)
        {
            throw new ForbiddenAccessException("Only the owning NGO may manage this claim.")
            {
                Code = "NOT_CLAIM_OWNER"
            };
        }
    }

    private static void EnsureParticipant(Reservation reservation, Guid userId)
    {
        if (reservation.NgoId != userId && reservation.Listing.DonorId != userId)
        {
            throw new ForbiddenAccessException("Only the donor or NGO on this claim may read it.")
            {
                Code = "NOT_CLAIM_PARTICIPANT"
            };
        }
    }

    private async Task NotifyStatusAsync(
        Reservation reservation,
        CancellationToken cancellationToken)
    {
        await _notifier.NotifyClaimStatusUpdated(
            new ClaimStatusUpdatedEvent(
                reservation.Id,
                reservation.ListingId,
                reservation.Status,
                reservation.VolunteerName ?? reservation.AssignedVolunteerName,
                reservation.VolunteerPhone,
                reservation.VolunteerVehicleNo,
                reservation.VolunteerAssignedAtUtc,
                reservation.OnTheWayAtUtc,
                reservation.PickedUpAtUtc,
                reservation.PickupProofPhotoUrl),
            reservation.Id,
            cancellationToken);
    }

    private static ClaimMessageDto MapMessage(ClaimChatMessage message) =>
        new(
            message.Id,
            message.ClaimId,
            message.SenderUserId,
            message.SenderName,
            message.SenderRole,
            message.Message,
            message.SentAtUtc);
}
