namespace FoodRedistribution.Application.DTOs.Admin;

/// <summary>Read-only projection of an append-only audit entry.</summary>
public sealed record AuditLogDto(
    long Id,
    Guid? ActorUserId,
    string? ActorRole,
    string Action,
    string EntityType,
    string EntityId,
    string? DetailsJson,
    string? IpAddress,
    DateTime CreatedAtUtc);
