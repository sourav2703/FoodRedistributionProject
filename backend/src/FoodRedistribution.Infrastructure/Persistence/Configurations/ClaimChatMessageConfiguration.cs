using FoodRedistribution.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FoodRedistribution.Infrastructure.Persistence.Configurations;

public class ClaimChatMessageConfiguration : IEntityTypeConfiguration<ClaimChatMessage>
{
    public void Configure(EntityTypeBuilder<ClaimChatMessage> builder)
    {
        builder.ToTable("ClaimChatMessages");

        builder.HasKey(m => m.Id);
        builder.Property(m => m.SenderName).HasMaxLength(150).IsRequired();
        builder.Property(m => m.SenderRole).HasMaxLength(32).IsRequired();
        builder.Property(m => m.Message).HasMaxLength(1000).IsRequired();
        builder.Property(m => m.SentAtUtc).HasColumnType("datetime2");
        builder.Property(m => m.CreatedAtUtc).HasColumnType("datetime2");

        builder.HasOne(m => m.Claim)
            .WithMany()
            .HasForeignKey(m => m.ClaimId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(m => new { m.ClaimId, m.SentAtUtc });
    }
}
