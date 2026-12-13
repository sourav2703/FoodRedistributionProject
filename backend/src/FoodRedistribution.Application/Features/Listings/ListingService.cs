using FoodRedistribution.Application.Common.Auditing;
using FoodRedistribution.Application.Common.Geo;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Listings;
using FoodRedistribution.Application.DTOs.Realtime;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Application.Features.Listings;

/// <summary>Surplus listing creation, the NGO live feed and the donor's own listing view.</summary>
public class ListingService
{
    private const int Nearest = 0;
    private const int ExpiringSoonest = 1;

    private readonly IApplicationDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly IRealTimeNotifier _notifier;
    private readonly IListingPhotoStorage _photoStorage;

    public ListingService(
        IApplicationDbContext db,
        IDateTimeProvider clock,
        IRealTimeNotifier notifier,
        IListingPhotoStorage photoStorage)
    {
        _db = db;
        _clock = clock;
        _notifier = notifier;
        _photoStorage = photoStorage;
    }

    public async Task<DonorListingDto> CreateAsync(
        Guid donorId,
        CreateListingRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var donor = await RequireApprovedActiveAsync(donorId, UserRole.FoodDonor, cancellationToken);
        var now = _clock.UtcNow;

        var listing = new FoodListing
        {
            DonorId = donor.Id,
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            FoodCategory = request.FoodCategory,
            TotalServings = request.TotalServings,
            RemainingServings = request.TotalServings,
            StorageCondition = request.StorageCondition,
            HygieneConfirmed = request.HygieneConfirmed,
            PreparedAtUtc = NormalizeUtc(request.PreparedAtUtc),
            ExpiresAtUtc = NormalizeUtc(request.ExpiresAtUtc),
            PickupAddress = request.PickupAddress.Trim(),
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            Status = ListingStatus.Available,
            CreatedAtUtc = now
        };

        _db.FoodListings.Add(listing);
        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: donor.Id,
            actorRole: donor.Role.ToString(),
            action: "ListingCreated",
            entityType: nameof(FoodListing),
            entityId: listing.Id,
            details: new
            {
                totalServings = listing.TotalServings,
                foodCategory = listing.FoodCategory.ToString(),
                expiresAtUtc = listing.ExpiresAtUtc
            },
            ipAddress: ipAddress,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);

        // Broadcast strictly after the write commits.
        await _notifier.NotifyNewListingAvailable(
            new NewListingAvailableEvent(
                listing.Id,
                listing.Title,
                listing.FoodCategory,
                listing.TotalServings,
                listing.RemainingServings,
                listing.StorageCondition,
                listing.ExpiresAtUtc,
                listing.PickupAddress,
                listing.Latitude,
                listing.Longitude),
            cancellationToken);

        return MapDonorListing(listing);
    }

    public async Task<IReadOnlyList<ListingFeedItemDto>> GetLiveAsync(
        Guid ngoId,
        double? latitude,
        double? longitude,
        FoodCategory? category,
        string? sortBy,
        CancellationToken cancellationToken = default)
    {
        var ngo = await RequireApprovedActiveAsync(ngoId, UserRole.VerifiedNGO, cancellationToken);
        var origin = ResolveOrigin(ngo, latitude, longitude);
        var sort = ParseSort(sortBy);
        var now = _clock.UtcNow;

        var query = _db.FoodListings
            .AsNoTracking()
            .Include(l => l.Donor)
            .Where(l => l.RemainingServings > 0
                        && l.ExpiresAtUtc > now
                        && (l.Status == ListingStatus.Available
                            || l.Status == ListingStatus.PartiallyReserved));

        if (category.HasValue)
        {
            query = query.Where(l => l.FoodCategory == category.Value);
        }

        var listings = await query.ToListAsync(cancellationToken);

        var projected = listings
            .Select(l => MapFeedItem(l, origin))
            .ToList();

        return sort == ExpiringSoonest
            ? projected.OrderBy(i => i.ExpiresAtUtc).ToList()
            : projected
                .OrderBy(i => i.DistanceKm ?? double.MaxValue)
                .ThenBy(i => i.ExpiresAtUtc)
                .ToList();
    }

    /// <summary>
    /// Anonymous Pan-India explorer feed. Returns active batches only and never exposes donor
    /// contact details or reservation OTPs.
    /// </summary>
    public async Task<IReadOnlyList<PublicListingDto>> GetPublicAsync(
        double? latitude,
        double? longitude,
        FoodCategory? category,
        string? search,
        string? sortBy,
        CancellationToken cancellationToken = default)
    {
        var origin = ResolveQueryOrigin(latitude, longitude);
        var sort = ParsePublicSort(sortBy, origin is not null);
        var now = _clock.UtcNow;

        var query = _db.FoodListings
            .AsNoTracking()
            .Include(l => l.Donor)
            .Where(l => l.RemainingServings > 0
                        && l.ExpiresAtUtc > now
                        && (l.Status == ListingStatus.Available
                            || l.Status == ListingStatus.PartiallyReserved));

        if (category.HasValue)
        {
            query = query.Where(l => l.FoodCategory == category.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(l =>
                l.Title.ToLower().Contains(term)
                || l.Donor.FullName.ToLower().Contains(term)
                || l.PickupAddress.ToLower().Contains(term));
        }

        var listings = await query.ToListAsync(cancellationToken);
        var projected = listings.Select(l => MapPublicItem(l, origin)).ToList();

        return sort == ExpiringSoonest
            ? projected.OrderBy(i => i.ExpiresAtUtc).ToList()
            : projected
                .OrderBy(i => i.DistanceKm ?? double.MaxValue)
                .ThenBy(i => i.ExpiresAtUtc)
                .ToList();
    }

    public async Task<IReadOnlyList<DonorListingDto>> GetMineAsync(
        Guid donorId,
        CancellationToken cancellationToken = default)
    {
        await RequireApprovedActiveAsync(donorId, UserRole.FoodDonor, cancellationToken);

        var listings = await _db.FoodListings
            .AsNoTracking()
            .Include(l => l.Reservations)
            .ThenInclude(r => r.Ngo)
            .Where(l => l.DonorId == donorId)
            .OrderByDescending(l => l.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return listings.Select(MapDonorListing).ToList();
    }

    /// <summary>Full listing projection for the shared /listings/:id detail page.</summary>
    public async Task<ListingDetailDto> GetByIdAsync(
        Guid listingId,
        CancellationToken cancellationToken = default)
    {
        var listing = await _db.FoodListings
            .AsNoTracking()
            .Include(l => l.Donor)
            .Include(l => l.Reservations)
            .ThenInclude(r => r.Ngo)
            .SingleOrDefaultAsync(l => l.Id == listingId, cancellationToken)
            ?? throw new NotFoundException("FoodListing", listingId);

        return new ListingDetailDto(
            listing.Id,
            listing.Title,
            listing.Description,
            listing.FoodCategory,
            listing.TotalServings,
            listing.RemainingServings,
            listing.StorageCondition,
            listing.HygieneConfirmed,
            listing.PreparedAtUtc,
            listing.ExpiresAtUtc,
            listing.PickupAddress,
            listing.Latitude,
            listing.Longitude,
            listing.Status,
            listing.CreatedAtUtc,
            listing.DonorId,
            listing.Donor.FullName,
            listing.Donor.PhoneNumber,
            listing.Donor.HygieneScore,
            listing.Reservations
                .OrderByDescending(r => r.ClaimedAtUtc)
                .Select(MapDonorReservation)
                .ToList(),
            listing.PhotoFileName is not null,
            PhotoUrlFor(listing));
    }

    /// <summary>
    /// Edits a completely unclaimed batch (Available, every serving remaining, no active claim)
    /// owned by the donor, then broadcasts the updated expiry/status to live clients.
    /// </summary>
    public async Task<DonorListingDto> UpdateUnclaimedAsync(
        Guid donorId,
        Guid listingId,
        UpdateListingRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var donor = await RequireApprovedActiveAsync(donorId, UserRole.FoodDonor, cancellationToken);

        var listing = await _db.FoodListings
            .Include(l => l.Reservations)
            .ThenInclude(r => r.Ngo)
            .SingleOrDefaultAsync(l => l.Id == listingId, cancellationToken)
            ?? throw new NotFoundException("FoodListing", listingId);

        if (listing.DonorId != donor.Id)
        {
            throw new ForbiddenAccessException("Only the owning donor may edit this batch.")
            {
                Code = "NOT_LISTING_OWNER"
            };
        }

        var hasActiveReservation = listing.Reservations
            .Any(r => r.Status == ReservationStatus.Reserved);

        if (listing.Status != ListingStatus.Available ||
            listing.RemainingServings != listing.TotalServings ||
            hasActiveReservation)
        {
            throw new ConflictException(
                "Only an unclaimed batch (Available with all servings remaining) can be edited.")
            {
                Code = "LISTING_NOT_EDITABLE"
            };
        }

        var now = _clock.UtcNow;

        listing.Title = request.Title.Trim();
        listing.Description = request.Description.Trim();
        listing.FoodCategory = request.FoodCategory;
        listing.TotalServings = request.TotalServings;
        listing.RemainingServings = request.TotalServings;
        listing.StorageCondition = request.StorageCondition;
        listing.ExpiresAtUtc = NormalizeUtc(request.ExpiresAtUtc);
        listing.PickupAddress = request.PickupAddress.Trim();
        listing.Latitude = request.Latitude;
        listing.Longitude = request.Longitude;
        listing.UpdatedAtUtc = now;

        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: donor.Id,
            actorRole: donor.Role.ToString(),
            action: "ListingUpdated",
            entityType: nameof(FoodListing),
            entityId: listing.Id,
            details: new
            {
                title = listing.Title,
                totalServings = listing.TotalServings,
                foodCategory = listing.FoodCategory.ToString(),
                expiresAtUtc = listing.ExpiresAtUtc
            },
            ipAddress: ipAddress,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);

        await _notifier.NotifyListingUpdated(
            new ListingUpdatedEvent(
                listing.Id,
                listing.RemainingServings,
                listing.Status,
                listing.ExpiresAtUtc),
            listing.DonorId,
            cancellationToken);

        return MapDonorListing(listing);
    }

    /// <summary>Stores or replaces the owning donor's food photo and returns the donor projection.</summary>
    public async Task<DonorListingDto> UploadPhotoAsync(
        Guid donorId,
        Guid listingId,
        string originalFileName,
        string contentType,
        Stream content,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var donor = await RequireApprovedActiveAsync(donorId, UserRole.FoodDonor, cancellationToken);

        var listing = await _db.FoodListings
            .Include(l => l.Reservations)
            .ThenInclude(r => r.Ngo)
            .SingleOrDefaultAsync(l => l.Id == listingId, cancellationToken)
            ?? throw new NotFoundException("FoodListing", listingId);

        if (listing.DonorId != donor.Id)
        {
            throw new ForbiddenAccessException("Only the owning donor may attach a photo to this batch.")
            {
                Code = "NOT_LISTING_OWNER"
            };
        }

        var stored = await _photoStorage.SaveAsync(
            originalFileName,
            contentType,
            content,
            cancellationToken);

        var previousPhoto = listing.PhotoFileName;
        var now = _clock.UtcNow;
        listing.PhotoFileName = stored.StoredFileName;
        listing.UpdatedAtUtc = now;

        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: donor.Id,
            actorRole: donor.Role.ToString(),
            action: "ListingPhotoUpdated",
            entityType: nameof(FoodListing),
            entityId: listing.Id,
            details: new { contentType = stored.ContentType, fileSizeBytes = stored.FileSizeBytes },
            ipAddress: ipAddress,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);

        if (previousPhoto is not null &&
            !string.Equals(previousPhoto, stored.StoredFileName, StringComparison.Ordinal))
        {
            try
            {
                await _photoStorage.DeleteAsync(previousPhoto, cancellationToken);
            }
            catch
            {
                // The database no longer references the old file; cleanup is best effort.
            }
        }

        return MapDonorListing(listing);
    }

    /// <summary>Opens a listing photo for anonymous streaming; null when none is attached.</summary>
    public async Task<(Stream Content, string ContentType)?> GetPhotoAsync(
        Guid listingId,
        CancellationToken cancellationToken = default)
    {
        var photoFileName = await _db.FoodListings
            .AsNoTracking()
            .Where(l => l.Id == listingId)
            .Select(l => l.PhotoFileName)
            .SingleOrDefaultAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(photoFileName))
        {
            return null;
        }

        try
        {
            var stream = await _photoStorage.OpenReadAsync(photoFileName, cancellationToken);
            return (stream, _photoStorage.GetContentType(photoFileName));
        }
        catch (NotFoundException)
        {
            return null;
        }
    }

    /// <summary>Anonymous environmental counters for the Public Home page.</summary>
    public async Task<PublicImpactDto> GetPublicImpactAsync(
        CancellationToken cancellationToken = default)
    {
        var totalServingsRescued = await _db.Reservations
            .AsNoTracking()
            .Where(r => r.Status == ReservationStatus.PickedUp)
            .SumAsync(r => (int?)r.ClaimedServings, cancellationToken) ?? 0;

        var now = _clock.UtcNow;
        var activeBatchesCount = await _db.FoodListings
            .AsNoTracking()
            .CountAsync(
                l => l.RemainingServings > 0
                     && l.ExpiresAtUtc > now
                     && (l.Status == ListingStatus.Available
                         || l.Status == ListingStatus.PartiallyReserved),
                cancellationToken);

        var verifiedPartnersCount = await _db.Users
            .AsNoTracking()
            .CountAsync(
                u => u.VerificationStatus == VerificationStatus.Approved
                     && (u.Role == UserRole.FoodDonor || u.Role == UserRole.VerifiedNGO),
                cancellationToken);

        var foodSavedKg = Math.Round(totalServingsRescued * 0.35, 1);
        var co2PreventedKg = Math.Round(foodSavedKg * 2.5, 1);

        return new PublicImpactDto(
            totalServingsRescued,
            foodSavedKg,
            co2PreventedKg,
            activeBatchesCount,
            verifiedPartnersCount);
    }

    /// <summary>
    /// Donor cancellation that is only permitted while the batch is completely unclaimed
    /// (status Available and every serving still remaining). The row is finalised as Expired and
    /// a ListingExpired event removes it from the NGO live feed.
    /// </summary>
    public async Task<DonorListingDto> CancelUnclaimedAsync(
        Guid donorId,
        Guid listingId,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var donor = await RequireApprovedActiveAsync(donorId, UserRole.FoodDonor, cancellationToken);

        var listing = await _db.FoodListings
            .Include(l => l.Reservations)
            .ThenInclude(r => r.Ngo)
            .SingleOrDefaultAsync(l => l.Id == listingId, cancellationToken)
            ?? throw new NotFoundException("FoodListing", listingId);

        if (listing.DonorId != donor.Id)
        {
            throw new ForbiddenAccessException("Only the owning donor may cancel this batch.")
            {
                Code = "NOT_LISTING_OWNER"
            };
        }

        var hasActiveReservation = listing.Reservations
            .Any(r => r.Status == ReservationStatus.Reserved);

        if (listing.Status != ListingStatus.Available ||
            listing.RemainingServings != listing.TotalServings ||
            hasActiveReservation)
        {
            throw new ConflictException(
                "Only an unclaimed batch (Available with all servings remaining) can be cancelled.")
            {
                Code = "LISTING_NOT_CANCELLABLE"
            };
        }

        var now = _clock.UtcNow;
        listing.Status = ListingStatus.Expired;
        listing.UpdatedAtUtc = now;

        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: donor.Id,
            actorRole: donor.Role.ToString(),
            action: "ListingCancelled",
            entityType: nameof(FoodListing),
            entityId: listing.Id,
            details: new
            {
                title = listing.Title,
                totalServings = listing.TotalServings,
                reason = "cancelledByDonorBeforeAnyClaim"
            },
            ipAddress: ipAddress,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);

        await _notifier.NotifyListingExpired(
            new ListingExpiredEvent(listing.Id, now),
            listing.DonorId,
            cancellationToken);

        return MapDonorListing(listing);
    }

    internal static async Task<User> RequireApprovedActiveAsync(
        IApplicationDbContext db,
        Guid userId,
        UserRole expectedRole,
        CancellationToken cancellationToken)
    {
        var user = await db.Users
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new ForbiddenAccessException("The authenticated account no longer exists.")
            {
                Code = "ACCOUNT_NOT_FOUND"
            };

        if (user.Role != expectedRole)
        {
            throw new ForbiddenAccessException($"This operation requires the {expectedRole} role.")
            {
                Code = "FORBIDDEN_ROLE"
            };
        }

        if (!user.IsActive)
        {
            throw new ForbiddenAccessException("This account has been deactivated.")
            {
                Code = "ACCOUNT_INACTIVE"
            };
        }

        if (user.VerificationStatus != VerificationStatus.Approved)
        {
            throw new ForbiddenAccessException(
                "This account must be approved before it can perform this operation.")
            {
                Code = user.VerificationStatus == VerificationStatus.Pending
                    ? "ACCOUNT_PENDING"
                    : "ACCOUNT_REJECTED"
            };
        }

        return user;
    }

    private async Task<User> RequireApprovedActiveAsync(
        Guid userId,
        UserRole expectedRole,
        CancellationToken cancellationToken) =>
        await RequireApprovedActiveAsync(_db, userId, expectedRole, cancellationToken);

    private static (double Latitude, double Longitude)? ResolveOrigin(
        User ngo,
        double? latitude,
        double? longitude)
    {
        if (latitude.HasValue ^ longitude.HasValue)
        {
            throw new DomainException("'lat' and 'lng' must be supplied together.")
            {
                Code = "INVALID_COORDINATES"
            };
        }

        if (latitude.HasValue && longitude.HasValue)
        {
            return (latitude.Value, longitude.Value);
        }

        return ngo.Latitude.HasValue && ngo.Longitude.HasValue
            ? (ngo.Latitude.Value, ngo.Longitude.Value)
            : null;
    }

    private static (double Latitude, double Longitude)? ResolveQueryOrigin(
        double? latitude,
        double? longitude)
    {
        if (latitude.HasValue ^ longitude.HasValue)
        {
            throw new DomainException("'lat' and 'lng' must be supplied together.")
            {
                Code = "INVALID_COORDINATES"
            };
        }

        return latitude.HasValue && longitude.HasValue
            ? (latitude.Value, longitude.Value)
            : null;
    }

    private static int ParsePublicSort(string? sortBy, bool hasOrigin)
    {
        if (string.IsNullOrWhiteSpace(sortBy))
        {
            return hasOrigin ? Nearest : ExpiringSoonest;
        }

        return sortBy.Trim().ToLowerInvariant() switch
        {
            "nearest" => hasOrigin ? Nearest : ExpiringSoonest,
            "expiringsoonest" => ExpiringSoonest,
            _ => throw new DomainException("sortBy must be 'nearest' or 'expiringSoonest'.")
            {
                Code = "INVALID_SORT"
            }
        };
    }

    private static PublicListingDto MapPublicItem(
        FoodListing listing,
        (double Latitude, double Longitude)? origin)
    {
        double? distanceKm = origin is null
            ? null
            : Math.Round(
                GeoDistance.CalculateKm(
                    origin.Value.Latitude,
                    origin.Value.Longitude,
                    listing.Latitude,
                    listing.Longitude),
                2);

        return new PublicListingDto(
            listing.Id,
            listing.Title,
            listing.FoodCategory,
            listing.Status,
            listing.TotalServings,
            listing.RemainingServings,
            listing.PickupAddress,
            listing.Latitude,
            listing.Longitude,
            listing.ExpiresAtUtc,
            listing.DonorId,
            listing.Donor.FullName,
            listing.Donor.HygieneScore,
            listing.HygieneConfirmed,
            distanceKm,
            listing.PhotoFileName is not null,
            PhotoUrlFor(listing));
    }

    private static int ParseSort(string? sortBy)
    {
        if (string.IsNullOrWhiteSpace(sortBy))
        {
            return Nearest;
        }

        return sortBy.Trim().ToLowerInvariant() switch
        {
            "nearest" => Nearest,
            "expiringsoonest" => ExpiringSoonest,
            _ => throw new DomainException("sortBy must be 'nearest' or 'expiringSoonest'.")
            {
                Code = "INVALID_SORT"
            }
        };
    }

    private static ListingFeedItemDto MapFeedItem(
        FoodListing listing,
        (double Latitude, double Longitude)? origin)
    {
        double? distanceKm = origin is null
            ? null
            : Math.Round(
                GeoDistance.CalculateKm(
                    origin.Value.Latitude,
                    origin.Value.Longitude,
                    listing.Latitude,
                    listing.Longitude),
                2);

        return new ListingFeedItemDto(
            listing.Id,
            listing.Title,
            listing.Description,
            listing.FoodCategory,
            listing.TotalServings,
            listing.RemainingServings,
            listing.StorageCondition,
            listing.PreparedAtUtc,
            listing.ExpiresAtUtc,
            listing.PickupAddress,
            listing.Latitude,
            listing.Longitude,
            listing.Status,
            listing.DonorId,
            listing.Donor.FullName,
            listing.Donor.HygieneScore,
            listing.HygieneConfirmed,
            distanceKm,
            listing.PhotoFileName is not null,
            PhotoUrlFor(listing));
    }

    private static DonorListingDto MapDonorListing(FoodListing listing) =>
        new(
            listing.Id,
            listing.Title,
            listing.Description,
            listing.FoodCategory,
            listing.TotalServings,
            listing.RemainingServings,
            listing.StorageCondition,
            listing.PreparedAtUtc,
            listing.ExpiresAtUtc,
            listing.PickupAddress,
            listing.Latitude,
            listing.Longitude,
            listing.Status,
            listing.CreatedAtUtc,
            listing.Reservations
                .OrderByDescending(r => r.ClaimedAtUtc)
                .Select(MapDonorReservation)
                .ToList(),
            listing.PhotoFileName is not null,
            PhotoUrlFor(listing));

    internal static string? PhotoUrlFor(FoodListing listing) =>
        listing.PhotoFileName is null ? null : $"/api/listings/{listing.Id}/photo";

    internal static DonorReservationDto MapDonorReservation(Reservation reservation) =>
        new(
            reservation.Id,
            reservation.NgoId,
            reservation.Ngo?.FullName ?? string.Empty,
            reservation.Ngo?.DistributingAgencyName,
            reservation.ClaimedServings,
            reservation.AssignedVolunteerName,
            reservation.Status,
            reservation.FreshnessVerified,
            reservation.QualityRemarks,
            reservation.ClaimedAtUtc,
            reservation.CompletedAtUtc,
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

    private static DateTime NormalizeUtc(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
}
