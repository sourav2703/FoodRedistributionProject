using System.Security.Cryptography;
using System.Text;
using FoodRedistribution.Application.Common.Auditing;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Claims;
using FoodRedistribution.Application.DTOs.Listings;
using FoodRedistribution.Application.DTOs.Realtime;
using FoodRedistribution.Application.DTOs.Reservations;
using FoodRedistribution.Application.Features.Listings;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Application.Features.Reservations;

/// <summary>
/// Capacity-based multi-NGO claims, OTP/freshness handover and cancellation. All mutating
/// paths commit before any SignalR event is dispatched.
/// </summary>
public class ReservationService
{
    private const decimal HygienePenalty = 0.5m;
    private const decimal MinimumHygieneScore = 1.0m;

    private readonly IApplicationDbContext _db;
    private readonly IOtpGenerator _otpGenerator;
    private readonly IRealTimeNotifier _notifier;
    private readonly IDateTimeProvider _clock;

    public ReservationService(
        IApplicationDbContext db,
        IOtpGenerator otpGenerator,
        IRealTimeNotifier notifier,
        IDateTimeProvider clock)
    {
        _db = db;
        _otpGenerator = otpGenerator;
        _notifier = notifier;
        _clock = clock;
    }

    public async Task<NgoReservationDto> ClaimAsync(
        Guid listingId,
        Guid ngoId,
        ClaimListingRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var ngo = await ListingService.RequireApprovedActiveAsync(
            _db,
            ngoId,
            UserRole.VerifiedNGO,
            cancellationToken);

        var now = _clock.UtcNow;
        Reservation reservation;
        FoodListing listing;

        await using (var transaction = await _db.BeginTransactionAsync(cancellationToken))
        {
            try
            {
                listing = await _db.FoodListings
                    .Include(l => l.Donor)
                    .SingleOrDefaultAsync(l => l.Id == listingId, cancellationToken)
                    ?? throw new NotFoundException("FoodListing", listingId);

                if (listing.Status is not (ListingStatus.Available or ListingStatus.PartiallyReserved))
                {
                    throw new ConflictException("This listing is no longer accepting claims.")
                    {
                        Code = "LISTING_NOT_AVAILABLE"
                    };
                }

                if (listing.ExpiresAtUtc <= now)
                {
                    throw new ConflictException("This listing has expired.")
                    {
                        Code = "LISTING_EXPIRED"
                    };
                }

                if (request.RequestedServings > listing.RemainingServings)
                {
                    throw new ConflictException("Not enough servings remain on this listing.")
                    {
                        Code = "LISTING_INSUFFICIENT_SERVINGS"
                    };
                }

                var capacity = ngo.MaxServingCapacity ?? 0;
                if (request.RequestedServings > capacity)
                {
                    throw new ConflictException(
                        $"This claim of {request.RequestedServings} servings exceeds the NGO capacity of {capacity}.")
                    {
                        Code = "LISTING_OVER_CAPACITY"
                    };
                }

                var hasActiveClaim = await _db.Reservations.AnyAsync(
                    r => r.ListingId == listingId
                         && r.NgoId == ngoId
                         && r.Status == ReservationStatus.Reserved,
                    cancellationToken);

                if (hasActiveClaim)
                {
                    throw new ConflictException("This NGO already holds an active claim on this listing.")
                    {
                        Code = "DUPLICATE_ACTIVE_CLAIM"
                    };
                }

                listing.RemainingServings -= request.RequestedServings;
                listing.Status = listing.RemainingServings == 0
                    ? ListingStatus.Reserved
                    : ListingStatus.PartiallyReserved;
                listing.UpdatedAtUtc = now;

                reservation = new Reservation
                {
                    ListingId = listing.Id,
                    NgoId = ngo.Id,
                    ClaimedServings = request.RequestedServings,
                    AssignedVolunteerName = request.AssignedVolunteerName.Trim(),
                    VolunteerName = request.AssignedVolunteerName.Trim(),
                    VolunteerAssignedAtUtc = now,
                    PickupOtpCode = _otpGenerator.Generate(),
                    Status = ReservationStatus.Reserved,
                    ClaimedAtUtc = now,
                    CreatedAtUtc = now
                };

                _db.Reservations.Add(reservation);
                _db.AuditLogs.Add(AuditLogFactory.Create(
                    actorUserId: ngo.Id,
                    actorRole: ngo.Role.ToString(),
                    action: "ReservationClaimed",
                    entityType: nameof(Reservation),
                    entityId: reservation.Id,
                    details: new
                    {
                        listingId = listing.Id,
                        claimedServings = reservation.ClaimedServings,
                        remainingServings = listing.RemainingServings,
                        listingStatus = listing.Status.ToString()
                    },
                    ipAddress: ipAddress,
                    createdAtUtc: now));

                try
                {
                    await _db.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                }
                catch (DbUpdateConcurrencyException)
                {
                    await transaction.RollbackAsync(cancellationToken);

                    // The listing RowVersion no longer matched: another NGO claimed first.
                    throw new ConcurrencyConflictException(
                        "The listing was modified by another request. Reload and retry.");
                }
                catch
                {
                    await transaction.RollbackAsync(cancellationToken);
                    throw;
                }
            }
            catch
            {
                await TryRollbackAsync(transaction, cancellationToken);
                throw;
            }
        }

        await _notifier.NotifyListingUpdated(MapListingUpdate(listing), listing.DonorId, cancellationToken);
        return MapNgoReservation(reservation, listing, ngo);
    }

    public async Task<DonorReservationDto> VerifyHandoverAsync(
        Guid reservationId,
        Guid donorId,
        VerifyHandoverRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var donor = await ListingService.RequireApprovedActiveAsync(
            _db,
            donorId,
            UserRole.FoodDonor,
            cancellationToken);

        var now = _clock.UtcNow;
        DonorReservationDto result;
        FoodListing listing;
        Guid ngoId;
        bool stale;
        string? staleRemarks = null;

        await using (var transaction = await _db.BeginTransactionAsync(cancellationToken))
        {
            try
            {
                var reservation = await _db.Reservations
                    .Include(r => r.Listing)
                    .Include(r => r.Ngo)
                    .SingleOrDefaultAsync(r => r.Id == reservationId, cancellationToken)
                    ?? throw new NotFoundException("Reservation", reservationId);

                listing = reservation.Listing;
                ngoId = reservation.NgoId;

                if (listing.DonorId != donor.Id)
                {
                    throw new ForbiddenAccessException("Only the owning donor may verify this handover.")
                    {
                        Code = "NOT_LISTING_OWNER"
                    };
                }

                if (reservation.Status != ReservationStatus.Reserved)
                {
                    throw new ConflictException("This reservation is not awaiting handover.")
                    {
                        Code = "RESERVATION_NOT_RESERVED"
                    };
                }

                if (!FixedTimeEquals(request.OtpCode ?? string.Empty, reservation.PickupOtpCode))
                {
                    throw new DomainException("The pickup OTP is incorrect.")
                    {
                        Code = "INVALID_OTP"
                    };
                }

                stale = !request.FreshnessVerified;

                if (!stale)
                {
                    reservation.Status = ReservationStatus.PickedUp;
                    reservation.FreshnessVerified = true;
                    reservation.QualityRemarks = string.IsNullOrWhiteSpace(request.QualityRemarks)
                        ? null
                        : request.QualityRemarks.Trim();
                    reservation.PickedUpAtUtc = now;
                    reservation.CompletedAtUtc = now;
                    reservation.UpdatedAtUtc = now;

                    await CompleteListingIfExhaustedAsync(listing, now, cancellationToken);

                    _db.AuditLogs.Add(AuditLogFactory.Create(
                        actorUserId: donor.Id,
                        actorRole: donor.Role.ToString(),
                        action: "ReservationPickedUp",
                        entityType: nameof(Reservation),
                        entityId: reservation.Id,
                        details: new
                        {
                            listingId = listing.Id,
                            ngoId = reservation.NgoId,
                            claimedServings = reservation.ClaimedServings,
                            listingStatus = listing.Status.ToString()
                        },
                        ipAddress: ipAddress,
                        createdAtUtc: now));
                }
                else
                {
                    staleRemarks = request.QualityRemarks?.Trim();
                    if (string.IsNullOrWhiteSpace(staleRemarks))
                    {
                        throw new DomainException(
                            "Quality remarks are required when food is rejected as stale.")
                        {
                            Code = "QUALITY_REMARKS_REQUIRED"
                        };
                    }

                    reservation.Status = ReservationStatus.RejectedStale;
                    reservation.FreshnessVerified = false;
                    reservation.QualityRemarks = staleRemarks;
                    reservation.CompletedAtUtc = now;
                    reservation.UpdatedAtUtc = now;

                    donor.HygieneScore = Math.Max(MinimumHygieneScore, donor.HygieneScore - HygienePenalty);
                    donor.UpdatedAtUtc = now;

                    await CompleteListingIfExhaustedAsync(listing, now, cancellationToken);

                    _db.AuditLogs.Add(AuditLogFactory.Create(
                        actorUserId: donor.Id,
                        actorRole: donor.Role.ToString(),
                        action: "QualityAlert",
                        entityType: nameof(Reservation),
                        entityId: reservation.Id,
                        details: new
                        {
                            listingId = listing.Id,
                            ngoId = reservation.NgoId,
                            claimedServings = reservation.ClaimedServings,
                            hygieneScore = donor.HygieneScore,
                            qualityRemarks = staleRemarks
                        },
                        ipAddress: ipAddress,
                        createdAtUtc: now));
                }

                result = ListingService.MapDonorReservation(reservation);

                try
                {
                    await _db.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                }
                catch (DbUpdateConcurrencyException)
                {
                    await transaction.RollbackAsync(cancellationToken);

                    throw new ConcurrencyConflictException(
                        "The reservation was modified by another request. Reload and retry.");
                }
                catch
                {
                    await transaction.RollbackAsync(cancellationToken);
                    throw;
                }
            }
            catch
            {
                await TryRollbackAsync(transaction, cancellationToken);
                throw;
            }
        }

        await _notifier.NotifyListingUpdated(MapListingUpdate(listing), listing.DonorId, cancellationToken);

        await _notifier.NotifyClaimStatusUpdated(
            new ClaimStatusUpdatedEvent(
                result.Id,
                listing.Id,
                result.Status,
                result.VolunteerName,
                result.VolunteerPhone,
                result.VolunteerVehicleNo,
                result.VolunteerAssignedAtUtc,
                result.OnTheWayAtUtc,
                result.PickedUpAtUtc,
                result.PickupProofPhotoUrl),
            reservationId,
            cancellationToken);

        if (stale)
        {
            await _notifier.NotifyQualityAlertLogged(
                new QualityAlertLoggedEvent(
                    reservationId,
                    listing.Id,
                    donor.Id,
                    ngoId,
                    donor.HygieneScore,
                    staleRemarks,
                    now),
                cancellationToken);
        }

        return result;
    }

    public async Task<NgoReservationDto> CancelAsync(
        Guid reservationId,
        Guid ngoId,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var ngo = await ListingService.RequireApprovedActiveAsync(
            _db,
            ngoId,
            UserRole.VerifiedNGO,
            cancellationToken);

        var now = _clock.UtcNow;
        Reservation reservation;
        FoodListing listing;

        await using (var transaction = await _db.BeginTransactionAsync(cancellationToken))
        {
            try
            {
                reservation = await _db.Reservations
                    .Include(r => r.Listing)
                    .ThenInclude(l => l.Donor)
                    .SingleOrDefaultAsync(r => r.Id == reservationId, cancellationToken)
                    ?? throw new NotFoundException("Reservation", reservationId);

                listing = reservation.Listing;

                if (reservation.NgoId != ngo.Id)
                {
                    throw new ForbiddenAccessException("Only the owning NGO may cancel this claim.")
                    {
                        Code = "NOT_RESERVATION_OWNER"
                    };
                }

                if (reservation.Status != ReservationStatus.Reserved)
                {
                    throw new ConflictException("Only an active claim can be cancelled.")
                    {
                        Code = "RESERVATION_NOT_CANCELLABLE"
                    };
                }

                if (listing.Status is ListingStatus.Completed or ListingStatus.Expired)
                {
                    throw new ConflictException("This listing is already finalised.")
                    {
                        Code = "LISTING_FINALIZED"
                    };
                }

                reservation.Status = ReservationStatus.Cancelled;
                reservation.CompletedAtUtc = now;
                reservation.UpdatedAtUtc = now;

                if (listing.ExpiresAtUtc > now)
                {
                    listing.RemainingServings = Math.Min(
                        listing.TotalServings,
                        listing.RemainingServings + reservation.ClaimedServings);

                    listing.Status = listing.RemainingServings == listing.TotalServings
                        ? ListingStatus.Available
                        : ListingStatus.PartiallyReserved;
                }
                else
                {
                    // Expired food is never re-listed; servings are intentionally not restored.
                    listing.Status = ListingStatus.Expired;
                }

                listing.UpdatedAtUtc = now;

                _db.AuditLogs.Add(AuditLogFactory.Create(
                    actorUserId: ngo.Id,
                    actorRole: ngo.Role.ToString(),
                    action: "ReservationCancelled",
                    entityType: nameof(Reservation),
                    entityId: reservation.Id,
                    details: new
                    {
                        listingId = listing.Id,
                        restoredServings = listing.ExpiresAtUtc > now ? reservation.ClaimedServings : 0,
                        remainingServings = listing.RemainingServings,
                        listingStatus = listing.Status.ToString()
                    },
                    ipAddress: ipAddress,
                    createdAtUtc: now));

                try
                {
                    await _db.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                }
                catch (DbUpdateConcurrencyException)
                {
                    await transaction.RollbackAsync(cancellationToken);

                    throw new ConcurrencyConflictException(
                        "The listing was modified by another request. Reload and retry.");
                }
                catch
                {
                    await transaction.RollbackAsync(cancellationToken);
                    throw;
                }
            }
            catch
            {
                await TryRollbackAsync(transaction, cancellationToken);
                throw;
            }
        }

        await _notifier.NotifyListingUpdated(MapListingUpdate(listing), listing.DonorId, cancellationToken);
        return MapNgoReservation(reservation, listing, ngo);
    }

    public async Task<IReadOnlyList<NgoReservationDto>> GetMineAsync(
        Guid ngoId,
        CancellationToken cancellationToken = default)
    {
        var ngo = await ListingService.RequireApprovedActiveAsync(
            _db,
            ngoId,
            UserRole.VerifiedNGO,
            cancellationToken);

        var reservations = await _db.Reservations
            .AsNoTracking()
            .Include(r => r.Listing)
            .ThenInclude(l => l.Donor)
            .Where(r => r.NgoId == ngo.Id)
            .OrderByDescending(r => r.ClaimedAtUtc)
            .ToListAsync(cancellationToken);

        return reservations
            .Select(r => MapNgoReservation(r, r.Listing, ngo))
            .ToList();
    }

    /// <summary>
    /// Single pickup projection for /pickups/:id. The owning NGO (or an admin) may read it,
    /// including the pickup OTP.
    /// </summary>
    public async Task<NgoReservationDto> GetByIdAsync(
        Guid reservationId,
        Guid userId,
        bool isAdmin,
        CancellationToken cancellationToken = default)
    {
        var reservation = await _db.Reservations
            .AsNoTracking()
            .Include(r => r.Listing)
            .ThenInclude(l => l.Donor)
            .Include(r => r.Ngo)
            .SingleOrDefaultAsync(r => r.Id == reservationId, cancellationToken)
            ?? throw new NotFoundException("Reservation", reservationId);

        if (!isAdmin && reservation.NgoId != userId)
        {
            throw new ForbiddenAccessException("Only the owning NGO may view this pickup.")
            {
                Code = "NOT_RESERVATION_OWNER"
            };
        }

        return MapNgoReservation(reservation, reservation.Listing, reservation.Ngo);
    }

    private async Task CompleteListingIfExhaustedAsync(
        FoodListing listing,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (listing.RemainingServings > 0)
        {
            return;
        }

        var reservations = await _db.Reservations
            .Where(r => r.ListingId == listing.Id)
            .ToListAsync(cancellationToken);

        if (reservations.Count == 0
            || reservations.Any(r => r.Status == ReservationStatus.Reserved)
            || !reservations.Any(r => r.Status == ReservationStatus.PickedUp))
        {
            return;
        }

        listing.Status = ListingStatus.Completed;
        listing.UpdatedAtUtc = now;
    }

    private static bool FixedTimeEquals(string provided, string expected)
    {
        var providedBytes = Encoding.UTF8.GetBytes(provided);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);

        return providedBytes.Length == expectedBytes.Length
               && CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes);
    }

    private static async Task TryRollbackAsync(
        ITransactionScope transaction,
        CancellationToken cancellationToken)
    {
        try
        {
            await transaction.RollbackAsync(cancellationToken);
        }
        catch
        {
            // A completed or disposed transaction cannot roll back; the original error wins.
        }
    }

    private static ListingUpdatedEvent MapListingUpdate(FoodListing listing) =>
        new(listing.Id, listing.RemainingServings, listing.Status, listing.ExpiresAtUtc);

    internal static NgoReservationDto MapNgoReservation(
        Reservation reservation,
        FoodListing listing,
        User ngo) =>
        new(
            reservation.Id,
            listing.Id,
            listing.Title,
            reservation.ClaimedServings,
            reservation.AssignedVolunteerName,
            reservation.PickupOtpCode,
            reservation.Status,
            reservation.FreshnessVerified,
            reservation.QualityRemarks,
            reservation.ClaimedAtUtc,
            reservation.CompletedAtUtc,
            listing.ExpiresAtUtc,
            listing.PickupAddress,
            listing.Latitude,
            listing.Longitude,
            listing.DonorId,
            listing.Donor?.FullName ?? string.Empty,
            listing.Donor?.PhoneNumber ?? string.Empty,
            ngo.DistributingAgencyName,
            listing.Description,
            listing.FoodCategory,
            listing.StorageCondition,
            listing.PreparedAtUtc,
            listing.TotalServings,
            listing.RemainingServings,
            listing.HygieneConfirmed,
            listing.Donor?.HygieneScore ?? 100m,
            reservation.VolunteerName ?? reservation.AssignedVolunteerName,
            reservation.VolunteerPhone,
            reservation.VolunteerVehicleNo,
            reservation.VolunteerAssignedAtUtc,
            reservation.OnTheWayAtUtc,
            reservation.PickedUpAtUtc
                ?? (reservation.Status == ReservationStatus.PickedUp
                    ? reservation.CompletedAtUtc
                    : null),
            reservation.PickupProofPhotoUrl,
            reservation.LastKnownLat,
            reservation.LastKnownLng,
            reservation.LocationUpdatedAtUtc);
}
