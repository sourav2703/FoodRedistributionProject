using System.Text.Json;
using FoodRedistribution.Domain.Entities;

namespace FoodRedistribution.Application.Common.Auditing;

/// <summary>Creates append-only audit entries. Never pass passwords, tokens or KYC bytes.</summary>
public static class AuditLogFactory
{
    public static AuditLog Create(
        Guid? actorUserId,
        string? actorRole,
        string action,
        string entityType,
        Guid entityId,
        object? details,
        string? ipAddress,
        DateTime createdAtUtc) =>
        new()
        {
            ActorUserId = actorUserId,
            ActorRole = actorRole,
            Action = action,
            EntityType = entityType,
            EntityId = entityId.ToString(),
            DetailsJson = details is null ? null : JsonSerializer.Serialize(details),
            IpAddress = ipAddress,
            CreatedAtUtc = createdAtUtc
        };
}
