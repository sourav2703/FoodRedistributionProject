using FoodRedistribution.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FoodRedistribution.Infrastructure.Persistence.Configurations;

public class FoodListingConfiguration : IEntityTypeConfiguration<FoodListing>
{
    private static readonly ValueConverter<double, decimal> CoordinateConverter =
        new(v => (decimal)v, v => (double)v);

    public void Configure(EntityTypeBuilder<FoodListing> builder)
    {
        builder.ToTable("FoodListings");

        builder.HasKey(l => l.Id);

        builder.Property(l => l.Title).HasMaxLength(200).IsRequired();
        builder.Property(l => l.Description).HasMaxLength(2000).IsRequired();
        builder.Property(l => l.PickupAddress).HasMaxLength(500).IsRequired();
        builder.Property(l => l.PhotoFileName).HasMaxLength(100);

        builder.Property(l => l.FoodCategory).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(l => l.StorageCondition).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(l => l.Status).HasConversion<string>().HasMaxLength(32).IsRequired();

        builder.Property(l => l.PreparedAtUtc).HasColumnType("datetime2");
        builder.Property(l => l.ExpiresAtUtc).HasColumnType("datetime2");
        builder.Property(l => l.CreatedAtUtc).HasColumnType("datetime2");
        builder.Property(l => l.UpdatedAtUtc).HasColumnType("datetime2");

        builder.Property(l => l.Latitude)
            .HasConversion(CoordinateConverter)
            .HasColumnType("decimal(9,6)");

        builder.Property(l => l.Longitude)
            .HasConversion(CoordinateConverter)
            .HasColumnType("decimal(9,6)");

        // SQL Server rowversion concurrency token; populated by the database on every update.
        builder.Property(l => l.RowVersion).IsRowVersion();

        // Restrict (not Cascade) on the donor relationship: User -> FoodListings -> Reservations
        // would otherwise create multiple cascade paths on SQL Server.
        builder.HasOne(l => l.Donor)
            .WithMany()
            .HasForeignKey(l => l.DonorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => new { l.Status, l.ExpiresAtUtc });
        builder.HasIndex(l => new { l.DonorId, l.CreatedAtUtc });
        builder.HasIndex(l => new { l.Latitude, l.Longitude });
    }
}
