using FoodRedistribution.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FoodRedistribution.Infrastructure.Persistence.Configurations;

public class VerificationDocumentConfiguration : IEntityTypeConfiguration<VerificationDocument>
{
    public void Configure(EntityTypeBuilder<VerificationDocument> builder)
    {
        builder.ToTable("VerificationDocuments");

        builder.HasKey(d => d.Id);

        builder.Property(d => d.OriginalFileName).HasMaxLength(260).IsRequired();
        builder.Property(d => d.StoredFileName).HasMaxLength(100).IsRequired();
        builder.Property(d => d.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(d => d.Sha256Hash).HasMaxLength(64).IsRequired();

        builder.Property(d => d.CreatedAtUtc).HasColumnType("datetime2");
        builder.Property(d => d.UpdatedAtUtc).HasColumnType("datetime2");

        builder.HasOne(d => d.User)
            .WithMany(u => u.VerificationDocuments)
            .HasForeignKey(d => d.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(d => d.UserId);
    }
}
