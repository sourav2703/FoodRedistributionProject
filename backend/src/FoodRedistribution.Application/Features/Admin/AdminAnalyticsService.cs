using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.Common.Models;
using FoodRedistribution.Application.DTOs.Admin;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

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

        var foodSavedKg = Math.Round(totalServingsRescued * 0.35, 1);
        var co2PreventedKg = Math.Round(foodSavedKg * 2.5, 1);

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
            byListingStatus,
            foodSavedKg,
            co2PreventedKg);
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

        var query = BuildAuditQuery(action, entityType, search);

        var totalCount = await query.CountAsync(cancellationToken);

        var rows = await query
            .OrderByDescending(a => a.CreatedAtUtc)
            .ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = await ProjectAuditLogsAsync(rows, cancellationToken);

        return new PagedResult<AuditLogDto>(items, totalCount, page, pageSize);
    }

    /// <summary>
    /// Unpaged, filtered audit rows for the Excel export. Capped so a runaway export cannot
    /// exhaust memory; 10,000 rows is far above the dissertation-scale dataset.
    /// </summary>
    public async Task<IReadOnlyList<AuditLogDto>> GetAuditLogsForExportAsync(
        string? action,
        string? entityType,
        string? search,
        CancellationToken cancellationToken = default)
    {
        var rows = await BuildAuditQuery(action, entityType, search)
            .OrderByDescending(a => a.CreatedAtUtc)
            .ThenByDescending(a => a.Id)
            .Take(10_000)
            .ToListAsync(cancellationToken);

        return await ProjectAuditLogsAsync(rows, cancellationToken);
    }

    private IQueryable<AuditLog> BuildAuditQuery(
        string? action,
        string? entityType,
        string? search)
    {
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
                || (a.DetailsJson != null && a.DetailsJson.ToLower().Contains(term))
                || (a.ActorUserId != null && _db.Users.Any(u =>
                    u.Id == a.ActorUserId &&
                    (u.FullName.ToLower().Contains(term) || u.Email.ToLower().Contains(term)))));
        }

        return query;
    }

    private async Task<List<AuditLogDto>> ProjectAuditLogsAsync(
        List<AuditLog> rows,
        CancellationToken cancellationToken)
    {
        var actorIds = rows
            .Where(a => a.ActorUserId.HasValue)
            .Select(a => a.ActorUserId!.Value)
            .Distinct()
            .ToList();

        var actors = actorIds.Count == 0
            ? new Dictionary<Guid, (string Name, string Email)>()
            : await _db.Users
                .AsNoTracking()
                .Where(u => actorIds.Contains(u.Id))
                .Select(u => new { u.Id, u.FullName, u.Email })
                .ToDictionaryAsync(
                    u => u.Id,
                    u => (u.FullName, u.Email),
                    cancellationToken);

        return rows
            .Select(a =>
            {
                (string Name, string Email)? actor = a.ActorUserId.HasValue &&
                                                     actors.TryGetValue(a.ActorUserId.Value, out var found)
                    ? found
                    : null;

                return new AuditLogDto(
                    a.Id,
                    a.ActorUserId,
                    a.ActorRole,
                    actor?.Name,
                    actor?.Email,
                    a.Action,
                    a.EntityType,
                    a.EntityId,
                    a.DetailsJson,
                    BuildSummary(a.Action, a.EntityType, a.DetailsJson),
                    a.IpAddress,
                    a.CreatedAtUtc);
            })
            .ToList();
    }

    /// <summary>
    /// Converts action + detailsJson into a sentence for the UI. IDs are deliberately omitted
    /// so the audit table never shows raw GUIDs.
    /// </summary>
    private static string? BuildSummary(string action, string entityType, string? detailsJson)
    {
        using var document = TryParse(detailsJson);
        var root = document?.RootElement;

        string? Text(string property) =>
            root is { ValueKind: JsonValueKind.Object } &&
            root.Value.TryGetProperty(property, out var value)
                ? value.ValueKind switch
                {
                    JsonValueKind.String => value.GetString(),
                    JsonValueKind.Number => value.GetRawText(),
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    _ => null
                }
                : null;

        static string RoleLabel(string? role) => role switch
        {
            "FoodDonor" => "food donor",
            "VerifiedNGO" => "NGO",
            "Admin" => "administrator",
            _ => role ?? "account"
        };

        return action switch
        {
            "UserRegistered" => $"Registered as a {RoleLabel(Text("role"))}.",
            "UserApproved" => $"Approved the {RoleLabel(Text("role"))} account after KYC review.",
            "UserRejected" => $"Rejected the account: {Text("reason") ?? "no reason recorded"}.",
            "UserActivated" => "Reactivated the account.",
            "UserDeactivated" => "Deactivated the account and revoked its sessions.",
            "KycResubmitted" =>
                $"Resubmitted {Text("replacementDocumentCount") ?? "new"} KYC document(s) for review.",
            "ListingCreated" =>
                $"Posted a surplus batch with {Text("totalServings") ?? "?"} servings" +
                (Text("foodCategory") is { } category ? $" ({category})." : "."),
            "ListingCancelled" =>
                $"Cancelled the unclaimed batch “{Text("title") ?? "untitled"}”.",
            "ListingExpired" =>
                $"Batch expired automatically; {Text("cancelledReservations") ?? "0"} claim(s) cancelled.",
            "ReservationClaimed" or "ReservationCreated" =>
                $"Claimed {Text("claimedServings") ?? "?"} servings; " +
                $"{Text("remainingServings") ?? "?"} remain on the batch.",
            "ReservationCancelled" =>
                $"Cancelled a claim and restored {Text("restoredServings") ?? "0"} servings.",
            "ReservationPickedUp" =>
                $"Verified a handover of {Text("claimedServings") ?? "?"} fresh servings.",
            "QualityAlert" or "StaleFoodRejected" =>
                $"Logged a stale-food quality alert: {Text("qualityRemarks") ?? "no remarks"} " +
                $"(hygiene {Text("hygieneScore") ?? "updated"}).",
            "ProfileUpdated" => "Updated profile contact, address or agency details.",
            "PasswordChanged" =>
                $"Changed the password and revoked {Text("revokedSessions") ?? "other"} session(s).",
            "PasswordReset" => "Reset the password via email OTP and revoked all sessions.",
            "LoggedOutAllDevices" =>
                $"Signed out all devices ({Text("revokedSessions") ?? "all"} session(s) revoked).",
            _ => HumanizeAction(action, entityType)
        };
    }

    private static JsonDocument? TryParse(string? detailsJson)
    {
        if (string.IsNullOrWhiteSpace(detailsJson))
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(detailsJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string HumanizeAction(string action, string entityType)
    {
        var label = System.Text.RegularExpressions.Regex
            .Replace(action, "(?<!^)([A-Z])", " $1")
            .ToLowerInvariant();

        return $"{char.ToUpperInvariant(label[0])}{label[1..]} ({entityType}).";
    }
}
