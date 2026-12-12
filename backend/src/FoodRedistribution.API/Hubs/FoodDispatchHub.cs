using System.Security.Claims;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.API.Hubs;

/// <summary>
/// Read-only real-time channel for surplus food broadcasts. Clients cannot trigger mutations
/// through the hub; they only join the groups that match their verified role.
/// </summary>
[Authorize]
public class FoodDispatchHub : Hub
{
    public const string VerifiedNgosGroup = "VerifiedNGOs";
    public const string AdminsGroup = "Admins";

    public static string DonorGroup(Guid donorId) => $"Donor_{donorId}";

    private readonly IApplicationDbContext _db;

    public FoodDispatchHub(IApplicationDbContext db)
    {
        _db = db;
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
}
