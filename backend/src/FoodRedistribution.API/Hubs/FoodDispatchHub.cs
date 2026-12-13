using System.Security.Claims;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Claims;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.API.Hubs;

/// <summary>
/// Real-time channel for surplus broadcasts plus claim-scoped live tracking: volunteer GPS,
/// donor↔NGO chat and status timeline updates.
/// </summary>
[Authorize]
public class FoodDispatchHub : Hub
{
    public const string VerifiedNgosGroup = "VerifiedNGOs";
    public const string AdminsGroup = "Admins";

    public static string DonorGroup(Guid donorId) => $"Donor_{donorId}";

    public static string ClaimGroup(Guid claimId) => $"Claim_{claimId}";

    private readonly IApplicationDbContext _db;
    private readonly IDateTimeProvider _clock;

    public FoodDispatchHub(IApplicationDbContext db, IDateTimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public override async Task OnConnectedAsync()
    {
        var rawUserId = Context.User?.FindFirstValue("sub")
                        ?? Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!Guid.TryParse(rawUserId, out var userId))
        {
            Context.Abort();
            return;
        }

        var user = await _db.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId, Context.ConnectionAborted);

        // Only approved, active accounts may subscribe to operational broadcasts.
        if (user is null || !user.IsActive || user.VerificationStatus != VerificationStatus.Approved)
        {
            Context.Abort();
            return;
        }

        switch (user.Role)
        {
            case UserRole.VerifiedNGO:
                await Groups.AddToGroupAsync(
                    Context.ConnectionId,
                    VerifiedNgosGroup,
                    Context.ConnectionAborted);
                break;

            case UserRole.FoodDonor:
                await Groups.AddToGroupAsync(
                    Context.ConnectionId,
                    DonorGroup(user.Id),
                    Context.ConnectionAborted);
                break;

            case UserRole.Admin:
                await Groups.AddToGroupAsync(
                    Context.ConnectionId,
                    AdminsGroup,
                    Context.ConnectionAborted);
                break;
        }

        await base.OnConnectedAsync();
    }

    /// <summary>Subscribes the caller to a claim's live tracking/chat group after ownership check.</summary>
    public async Task JoinClaimGroup(Guid claimId)
    {
        var userId = RequireUserId();
        var reservation = await LoadClaimAsync(claimId);

        EnsureParticipant(reservation, userId);

        await Groups.AddToGroupAsync(
            Context.ConnectionId,
            ClaimGroup(claimId),
            Context.ConnectionAborted);
    }

    public async Task LeaveClaimGroup(Guid claimId)
    {
        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId,
            ClaimGroup(claimId),
            Context.ConnectionAborted);
    }

    /// <summary>NGO volunteer GPS ping: persists the last-known point and broadcasts it.</summary>
    public async Task UpdateVolunteerLocation(Guid claimId, double lat, double lng)
    {
        var userId = RequireUserId();

        if (lat is < -90 or > 90 || lng is < -180 or > 180)
        {
            throw new HubException("Coordinates are outside the valid range.");
        }

        var reservation = await LoadClaimAsync(claimId);

        if (reservation.NgoId != userId)
        {
            throw new HubException("Only the owning NGO may update the volunteer location.");
        }

        var now = _clock.UtcNow;
        reservation.LastKnownLat = Math.Round(lat, 6);
        reservation.LastKnownLng = Math.Round(lng, 6);
        reservation.LocationUpdatedAtUtc = now;
        reservation.UpdatedAtUtc = now;

        await _db.SaveChangesAsync(Context.ConnectionAborted);

        await Clients
            .Group(ClaimGroup(claimId))
            .SendAsync(
                "VolunteerLocationUpdated",
                new VolunteerLocationUpdatedEvent(
                    claimId,
                    reservation.LastKnownLat.Value,
                    reservation.LastKnownLng.Value,
                    now),
                Context.ConnectionAborted);
    }

    /// <summary>Persists a donor↔NGO chat line and broadcasts it to the claim group.</summary>
    public async Task SendClaimMessage(Guid claimId, string message)
    {
        var userId = RequireUserId();
        var text = (message ?? string.Empty).Trim();

        if (text.Length is < 1 or > 1000)
        {
            throw new HubException("Messages must be 1 to 1000 characters.");
        }

        var reservation = await LoadClaimAsync(claimId);
        EnsureParticipant(reservation, userId);

        var sender = await _db.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId, Context.ConnectionAborted)
            ?? throw new HubException("The authenticated account no longer exists.");

        var now = _clock.UtcNow;
        var entity = new ClaimChatMessage
        {
            ClaimId = claimId,
            SenderUserId = userId,
            SenderName = sender.FullName,
            SenderRole = sender.Role.ToString(),
            Message = text,
            SentAtUtc = now,
            CreatedAtUtc = now
        };

        _db.ClaimChatMessages.Add(entity);
        await _db.SaveChangesAsync(Context.ConnectionAborted);

        await Clients
            .Group(ClaimGroup(claimId))
            .SendAsync(
                "ReceiveClaimMessage",
                new ClaimMessageDto(
                    entity.Id,
                    entity.ClaimId,
                    entity.SenderUserId,
                    entity.SenderName,
                    entity.SenderRole,
                    entity.Message,
                    entity.SentAtUtc),
                Context.ConnectionAborted);
    }

    private Guid RequireUserId()
    {
        var rawUserId = Context.User?.FindFirstValue("sub")
                        ?? Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!Guid.TryParse(rawUserId, out var userId))
        {
            throw new HubException("The connection is not associated with a valid user.");
        }

        return userId;
    }

    private async Task<Reservation> LoadClaimAsync(Guid claimId) =>
        await _db.Reservations
            .Include(reservation => reservation.Listing)
            .SingleOrDefaultAsync(
                reservation => reservation.Id == claimId,
                Context.ConnectionAborted)
        ?? throw new HubException("The claim was not found.");

    private static void EnsureParticipant(Reservation reservation, Guid userId)
    {
        if (reservation.NgoId != userId && reservation.Listing.DonorId != userId)
        {
            throw new HubException("Only the donor or NGO on this claim may join it.");
        }
    }
}
