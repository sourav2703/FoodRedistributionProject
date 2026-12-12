namespace FoodRedistribution.Domain.Entities;

/// <summary>Append-only audit trail. Updates and deletes are rejected by AppDbContext.</summary>
public class AuditLog
{
    public long Id { get; set; }
    public Guid? ActorUserId { get; set; }
    public string? ActorRole { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string? DetailsJson { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
