using System.ComponentModel.DataAnnotations;
using FoodRedistribution.Domain.Common;
using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Domain.Entities;

public class FoodListing : BaseEntity
{
    public Guid DonorId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public FoodCategory FoodCategory { get; set; }
    public int TotalServings { get; set; }
    public int RemainingServings { get; set; }
    public StorageCondition StorageCondition { get; set; }
    public bool HygieneConfirmed { get; set; }
    public DateTime PreparedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public string PickupAddress { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public ListingStatus Status { get; set; } = ListingStatus.Available;

    /// <summary>Generated file name inside App_Data/listing-photos; null when no photo was uploaded.</summary>
    public string? PhotoFileName { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public User Donor { get; set; } = null!;
    public ICollection<Reservation> Reservations { get; set; } = new List<Reservation>();
}
