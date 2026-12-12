using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Admin;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Application.Features.Admin;

/// <summary>
/// Admin-only, read-only listing directory. Filters are optional and combine with AND;
/// <c>search</c> matches the listing title, the donor organisation name or the pickup address.
/// Results are always newest-first.
/// </summary>
public class AdminListingService
{
    private readonly IApplicationDbContext _db;

    public AdminListingService(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<AdminListingDto>> GetListingsAsync(
        ListingStatus? status,
        FoodCategory? category,
        string? search,
        CancellationToken cancellationToken = default)
    {
        var query = _db.FoodListings
            .AsNoTracking()
            .Include(l => l.Donor)
            .Include(l => l.Reservations)
            .ThenInclude(r => r.Ngo)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(l => l.Status == status.Value);
        }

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

        var listings = await query
            .OrderByDescending(l => l.CreatedAtUtc)
            .ThenByDescending(l => l.Id)
            .ToListAsync(cancellationToken);

        return listings.Select(Map).ToList();
    }

    private static AdminListingDto Map(FoodListing listing)
    {
        var reservations = listing.Reservations
            .OrderByDescending(r => r.ClaimedAtUtc)
            .Select(r => new AdminListingReservationDto(
                r.Id,
                r.Ngo?.FullName ?? string.Empty,
                r.ClaimedServings,
                r.Status,
                r.AssignedVolunteerName,
                r.ClaimedAtUtc))
            .ToList();

        return new AdminListingDto(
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
            listing.Donor.HygieneScore,
            reservations.Count,
            reservations);
    }
}
