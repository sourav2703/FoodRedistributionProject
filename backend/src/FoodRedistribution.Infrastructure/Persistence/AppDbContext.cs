using System.Data;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Infrastructure.Persistence;

public class AppDbContext : DbContext, IApplicationDbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<VerificationDocument> VerificationDocuments => Set<VerificationDocument>();
    public DbSet<FoodListing> FoodListings => Set<FoodListing>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<ClaimChatMessage> ClaimChatMessages => Set<ClaimChatMessage>();
    public DbSet<HandoverRating> HandoverRatings => Set<HandoverRating>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }

    public override int SaveChanges()
    {
        EnsureAuditLogsAreAppendOnly();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        EnsureAuditLogsAreAppendOnly();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnsureAuditLogsAreAppendOnly();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public async Task<ITransactionScope> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        // The InMemory provider used by unit tests has no transaction support.
        if (Database.ProviderName?.Contains("InMemory", StringComparison.OrdinalIgnoreCase) == true)
        {
            return NoOpTransactionScope.Instance;
        }

        var transaction = await Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        return new EfTransactionScope(transaction);
    }

    /// <summary>
    /// AuditLog is an append-only table. Any tracked Modified/Deleted entry is a programming
    /// error and is rejected before it reaches SQL Server.
    /// </summary>
    private void EnsureAuditLogsAreAppendOnly()
    {
        var illegal = ChangeTracker
            .Entries<AuditLog>()
            .Where(e => e.State is EntityState.Modified or EntityState.Deleted)
            .ToList();

        if (illegal.Count > 0)
        {
            throw new DomainException(
                "Audit logs are append-only; updates and deletions are not permitted.");
        }
    }
}
