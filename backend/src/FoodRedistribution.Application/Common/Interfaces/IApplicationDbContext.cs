using FoodRedistribution.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<User> Users { get; }
    DbSet<VerificationDocument> VerificationDocuments { get; }
    DbSet<FoodListing> FoodListings { get; }
    DbSet<Reservation> Reservations { get; }
    DbSet<ClaimChatMessage> ClaimChatMessages { get; }
    DbSet<HandoverRating> HandoverRatings { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<AuditLog> AuditLogs { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a database transaction for atomic write paths (claims, handovers, cancellations).
    /// Providers without transaction support return a no-op scope.
    /// </summary>
    Task<ITransactionScope> BeginTransactionAsync(CancellationToken cancellationToken = default);
}
