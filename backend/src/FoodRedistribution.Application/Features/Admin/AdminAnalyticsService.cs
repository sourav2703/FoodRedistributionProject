using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.Common.Models;
using FoodRedistribution.Application.DTOs.Admin;
using FoodRedistribution.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Application.Features.Admin;

/// <summary>
/// Read-only admin reporting: Chart.js dashboard aggregates and the searchable audit trail.
/// </summary>
public class AdminAnalyticsService
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;

    private static readonly ListingStatus[] ActiveStatuses =
    {
        ListingStatus.Available,
        ListingStatus.PartiallyReserved,
        ListingStatus.Reserved
    };

    private readonly IApplicationDbContext _db;

    public AdminAnalyticsService(IApplicationDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Computes waste-mitigation metrics. Snapshot projections keep the aggregation portable
    /// across SQL Server and the in-memory test provider.
    /// </summary>
    public async Task<AdminAnalyticsDto> GetAnalyticsAsync(CancellationToken cancellationToken = default)
    {
        var listings = await _db.FoodListings
            .AsNoTracking()
            .Select(l => new
            {
                l.FoodCategory,
                l.Status,
                l.TotalServings,
                PickedUpServings = l.Reservations
                    .Where(r => r.Status == ReservationStatus.PickedUp)
                    .Sum(r => (int?)r.ClaimedServings) ?? 0
            })
            .ToListAsync(cancellationToken);

        var staleQualityFlagsCount = await _db.Reservations
            .AsNoTracking()
            .CountAsync(r => r.Status == ReservationStatus.RejectedStale, cancellationToken);

        var approvedDonors = await _db.Users
            .AsNoTracking()
            .CountAsync(
                u => u.Role == UserRole.FoodDonor && u.VerificationStatus == VerificationStatus.Approved,
                cancellationToken);

        var approvedNgos = await _db.Users
            .AsNoTracking()
            .CountAsync(
                u => u.Role == UserRole.VerifiedNGO && u.VerificationStatus == VerificationStatus.Approved,
                cancellationToken);

        var pendingKycCount = await _db.Users
            .AsNoTracking()
            .CountAsync(u => u.VerificationStatus == VerificationStatus.Pending, cancellationToken);

        var deactivatedAccountsCount = await _db.Users
            .AsNoTracking()
            .CountAsync(u => !u.IsActive, cancellationToken);

        var totalListings = listings.Count;
        var activeListings = listings.Count(l => ActiveStatuses.Contains(l.Status));
        var totalServingsPosted = listings.Sum(l => l.TotalServings);
        var totalServingsRescued = listings.Sum(l => l.PickedUpServings);
        var totalServingsExpired = listings
            .Where(l => l.Status == ListingStatus.Expired)
            .Sum(l => l.TotalServings);

        var wasteMitigationRatePercent = totalServingsPosted == 0
            ? 0d
            : Math.Round(
                totalServingsRescued * 100d / totalServingsPosted,
                2,
                MidpointRounding.AwayFromZero);

        var byCategory = listings
            .GroupBy(l => l.FoodCategory)
            .OrderBy(g => g.Key)
            .Select(g => new CategoryAnalyticsDto(
                g.Key,
                g.Sum(l => l.TotalServings),
                g.Sum(l => l.PickedUpServings),
                g.Where(l => l.Status == ListingStatus.Expired).Sum(l => l.TotalServings)))
            .ToList();

        var byListingStatus = listings
            .GroupBy(l => l.Status)
            .OrderBy(g => g.Key)
            .Select(g => new ListingStatusCountDto(g.Key, g.Count()))
            .ToList();

        return new AdminAnalyticsDto(
            totalListings,
            activeListings,
            totalServingsPosted,
            totalServingsRescued,
            totalServingsExpired,
            wasteMitigationRatePercent,
            staleQualityFlagsCount,
            approvedDonors,
            approvedNgos,
            pendingKycCount,
            deactivatedAccountsCount,
            byCategory,
            byListingStatus);
    }

    /// <summary>
    /// Paged audit trail, newest first. <paramref name="action"/> and
    /// <paramref name="entityType"/> are exact filters; <paramref name="search"/> is a
    /// case-insensitive contains over action, entity type/id, actor role and details.
    /// </summary>
    public async Task<PagedResult<AuditLogDto>> GetAuditLogsAsync(
        string? action,
        string? entityType,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize < 1 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize);

        var query = _db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(action))
        {
            var actionFilter = action.Trim();
            query = query.Where(a => a.Action == actionFilter);
        }

        if (!string.IsNullOrWhiteSpace(entityType))
        {
            var entityFilter = entityType.Trim();
            query = query.Where(a => a.EntityType == entityFilter);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(a =>
                a.Action.ToLower().Contains(term)
                || a.EntityType.ToLower().Contains(term)
                || a.EntityId.ToLower().Contains(term)
                || (a.ActorRole != null && a.ActorRole.ToLower().Contains(term))
                || (a.DetailsJson != null && a.DetailsJson.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(a => a.CreatedAtUtc)
            .ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AuditLogDto(
                a.Id,
                a.ActorUserId,
                a.ActorRole,
                a.Action,
                a.EntityType,
                a.EntityId,
                a.DetailsJson,
                a.IpAddress,
                a.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResult<AuditLogDto>(items, totalCount, page, pageSize);
    }
}
