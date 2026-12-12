using Microsoft.AspNetCore.Authorization;

namespace FoodRedistribution.API.Authorization;

/// <summary>Requires the JWT subject to still exist and be active in the database.</summary>
public sealed class ActiveAccountRequirement : IAuthorizationRequirement
{
}
