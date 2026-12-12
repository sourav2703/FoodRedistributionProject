using FoodRedistribution.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FoodRedistribution.Infrastructure.Persistence.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    private static readonly ValueConverter<double, decimal> CoordinateConverter =
        new(v => (decimal)v, v => (double)v);

    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");

        builder.HasKey(u => u.Id);

        builder.Property(u => u.FullName).HasMaxLength(150).IsRequired();
        builder.Property(u => u.Email).HasMaxLength(256).IsRequired();
        builder.Property(u => u.PasswordHash).HasMaxLength(100).IsRequired();
        builder.Property(u => u.PhoneNumber).HasMaxLength(20).IsRequired();
        builder.Property(u => u.Address).HasMaxLength(500);

        builder.Property(u => u.Role).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(u => u.VerificationStatus).HasConversion<string>().HasMaxLength(32).IsRequired();

        builder.Property(u => u.FssaiLicenseNumber).HasMaxLength(50);
        builder.Property(u => u.TradeOrGstNumber).HasMaxLength(50);
        builder.Property(u => u.NgoRegistrationNumber).HasMaxLength(50);
        builder.Property(u => u.DistributingAgencyName).HasMaxLength(200);
        builder.Property(u => u.RejectionReason).HasMaxLength(1000);

        builder.Property(u => u.HygieneScore).HasPrecision(5, 2).IsRequired();

        builder.Property(u => u.Latitude)
            .HasConversion(CoordinateConverter)
            .HasColumnType("decimal(9,6)");

        builder.Property(u => u.Longitude)
            .HasConversion(CoordinateConverter)
            .HasColumnType("decimal(9,6)");

        builder.Property(u => u.CreatedAtUtc).HasColumnType("datetime2");
        builder.Property(u => u.UpdatedAtUtc).HasColumnType("datetime2");
        builder.Property(u => u.ReviewedAtUtc).HasColumnType("datetime2");

        builder.HasIndex(u => u.Email).IsUnique();
        builder.HasIndex(u => u.VerificationStatus);
    }
}
