namespace FoodRedistribution.Application.DTOs.Admin;

/// <summary>
/// Read-only projection of an append-only audit entry. Actor identity and a human-readable
/// summary are resolved server-side so the admin table never renders raw GUIDs or JSON.
/// </summary>
public sealed record AuditLogDto(
    long Id,
    Guid? ActorUserId,
    string? ActorRole,
    string? ActorName,
    string? ActorEmail,
    string Action,
    string EntityType,
    string EntityId,
    string? DetailsJson,
    string? Summary,
    string? IpAddress,
    DateTime CreatedAtUtc);
