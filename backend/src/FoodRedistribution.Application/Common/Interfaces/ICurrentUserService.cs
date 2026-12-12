namespace FoodRedistribution.Application.Common.Interfaces;

/// <summary>Ambient information about the authenticated caller of the current request.</summary>
public interface ICurrentUserService
{
    Guid? UserId { get; }
    string? Role { get; }
    string? IpAddress { get; }
}
