using FoodRedistribution.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<User> Users { get; }
    DbSet<VerificationDocument> VerificationDocuments { get; }
    DbSet<FoodListing> FoodListings { get; }
    DbSet<Reservation> Reservations { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<AuditLog> AuditLogs { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
