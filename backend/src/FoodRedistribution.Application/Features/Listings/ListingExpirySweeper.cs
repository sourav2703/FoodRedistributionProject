using FoodRedistribution.Application.Common.Auditing;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Realtime;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Application.Features.Listings;

/// <summary>
/// Marks overdue listings as expired and cancels their unpicked reservations without restoring
/// servings. Extracted from the hosted service so the sweep is unit-testable.
/// </summary>
public class ListingExpirySweeper
{
    private readonly IApplicationDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly IRealTimeNotifier _notifier;

    public ListingExpirySweeper(
        IApplicationDbContext db,
        IDateTimeProvider clock,
        IRealTimeNotifier notifier)
    {
        _db = db;
        _clock = clock;
        _notifier = notifier;
    }

    /// <returns>The number of listings transitioned to <see cref="ListingStatus.Expired"/>.</returns>
    public async Task<int> SweepAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;

        var due = await _db.FoodListings
            .Include(l => l.Reservations)
            .Where(l => l.ExpiresAtUtc <= now
                        && (l.Status == ListingStatus.Available
                            || l.Status == ListingStatus.PartiallyReserved
                            || l.Status == ListingStatus.Reserved))
            .ToListAsync(cancellationToken);

        if (due.Count == 0)
        {
            return 0;
        }

        var expired = new List<FoodListing>(due.Count);

        foreach (var listing in due)
        {
            var cancelled = 0;

            foreach (var reservation in listing.Reservations
                         .Where(r => r.Status == ReservationStatus.Reserved))
            {
                // Already-picked-up (and other terminal) reservations are left untouched.
                reservation.Status = ReservationStatus.Cancelled;
                reservation.CompletedAtUtc = now;
                reservation.UpdatedAtUtc = now;
                cancelled++;
            }

            listing.Status = ListingStatus.Expired;
            listing.UpdatedAtUtc = now;

            _db.AuditLogs.Add(AuditLogFactory.Create(
                actorUserId: null,
                actorRole: null,
                action: "ListingExpired",
                entityType: nameof(FoodListing),
                entityId: listing.Id,
                details: new
                {
                    expiredAtUtc = now,
                    cancelledReservations = cancelled
                },
                ipAddress: null,
                createdAtUtc: now));

            expired.Add(listing);
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another instance won the race for these rows. The status predicate keeps the
            // sweep idempotent, so the next tick simply picks up anything still pending.
            return 0;
        }

        foreach (var listing in expired)
        {
            await _notifier.NotifyListingExpired(
                new ListingExpiredEvent(listing.Id, now),
                listing.DonorId,
                cancellationToken);
        }

        return expired.Count;
    }
}
