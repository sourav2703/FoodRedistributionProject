using FoodRedistribution.Domain.Common;

namespace FoodRedistribution.Domain.Entities;

public class VerificationDocument : BaseEntity
{
    public Guid UserId { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string StoredFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public string Sha256Hash { get; set; } = string.Empty;

    public User User { get; set; } = null!;
}
