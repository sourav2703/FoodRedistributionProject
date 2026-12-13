using FoodRedistribution.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FoodRedistribution.Infrastructure.Persistence.Configurations;

public class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.ToTable("Reservations");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.AssignedVolunteerName).HasMaxLength(150).IsRequired();
        builder.Property(r => r.VolunteerName).HasMaxLength(150);
        builder.Property(r => r.VolunteerPhone).HasMaxLength(20);
        builder.Property(r => r.VolunteerVehicleNo).HasMaxLength(30);
        builder.Property(r => r.PickupOtpCode).HasMaxLength(6).IsRequired();
        builder.Property(r => r.QualityRemarks).HasMaxLength(1000);
        builder.Property(r => r.PickupProofPhotoUrl).HasMaxLength(500);

        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(32).IsRequired();

        builder.Property(r => r.ClaimedAtUtc).HasColumnType("datetime2");
        builder.Property(r => r.CompletedAtUtc).HasColumnType("datetime2");
        builder.Property(r => r.VolunteerAssignedAtUtc).HasColumnType("datetime2");
        builder.Property(r => r.OnTheWayAtUtc).HasColumnType("datetime2");
        builder.Property(r => r.PickedUpAtUtc).HasColumnType("datetime2");
        builder.Property(r => r.LocationUpdatedAtUtc).HasColumnType("datetime2");
        builder.Property(r => r.CreatedAtUtc).HasColumnType("datetime2");
        builder.Property(r => r.UpdatedAtUtc).HasColumnType("datetime2");

        builder.HasOne(r => r.Listing)
            .WithMany(l => l.Reservations)
            .HasForeignKey(r => r.ListingId)
            .OnDelete(DeleteBehavior.Cascade);

        // Restrict to avoid a second cascade path from Users to Reservations.
        builder.HasOne(r => r.Ngo)
            .WithMany()
            .HasForeignKey(r => r.NgoId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => new { r.ListingId, r.Status });
        builder.HasIndex(r => new { r.NgoId, r.Status });

        // A given NGO may hold at most one active (Reserved) claim per listing.
        builder.HasIndex(r => new { r.ListingId, r.NgoId })
            .HasFilter("[Status] = 'Reserved'")
            .IsUnique()
            .HasDatabaseName("IX_Reservations_ListingId_NgoId_Active");
    }
}
