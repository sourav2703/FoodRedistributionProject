using System.Security.Claims;
using FoodRedistribution.Application.Common.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.API.Authorization;

/// <summary>
/// DB-backed check used by the reusable <c>VerifiedActiveUser</c> policy so a deactivated
/// account is rejected before its access token expires.
/// </summary>
public sealed class ActiveAccountAuthorizationHandler : AuthorizationHandler<ActiveAccountRequirement>
{
    private readonly IApplicationDbContext _db;

    public ActiveAccountAuthorizationHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        ActiveAccountRequirement requirement)
    {
        var rawUserId = context.User.FindFirstValue("sub")
                        ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!Guid.TryParse(rawUserId, out var userId))
        {
            return;
        }

        var isActive = await _db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => (bool?)u.IsActive)
            .SingleOrDefaultAsync();

        if (isActive == true)
        {
            context.Succeed(requirement);
        }
    }
}
