using FoodRedistribution.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FoodRedistribution.Infrastructure.Persistence.Configurations;

public class HandoverRatingConfiguration : IEntityTypeConfiguration<HandoverRating>
{
    public void Configure(EntityTypeBuilder<HandoverRating> builder)
    {
        builder.ToTable("HandoverRatings");

        builder.HasKey(r => r.Id);
        builder.Property(r => r.Tags).HasMaxLength(300).IsRequired();
        builder.Property(r => r.Comment).HasMaxLength(1000);
        builder.Property(r => r.CreatedAtUtc).HasColumnType("datetime2");

        builder.HasOne(r => r.Claim)
            .WithMany()
            .HasForeignKey(r => r.ClaimId)
            .OnDelete(DeleteBehavior.Cascade);

        // One review per participant per claim.
        builder.HasIndex(r => new { r.ClaimId, r.FromUserId }).IsUnique();
        builder.HasIndex(r => new { r.ToUserId, r.CreatedAtUtc });
    }
}
