using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Realtime;
using FoodRedistribution.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Tests.Unit;

internal static class TestDb
{
    public static DbContextOptions<AppDbContext> NewOptions(string? name = null) =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(name ?? $"unit-{Guid.NewGuid():N}")
            .Options;

    public static AppDbContext Create(DbContextOptions<AppDbContext> options) => new(options);
}

internal sealed class FixedDateTimeProvider : IDateTimeProvider
{
    public FixedDateTimeProvider(DateTime utcNow)
    {
        UtcNow = utcNow;
    }

    public DateTime UtcNow { get; set; }
}

internal sealed class StubOtpGenerator : IOtpGenerator
{
    private readonly Queue<string> _codes;

    public StubOtpGenerator(params string[] codes)
    {
        _codes = new Queue<string>(codes);
    }

    public string Generate() => _codes.Count > 0 ? _codes.Dequeue() : "123456";
}

internal sealed class RecordingRealTimeNotifier : IRealTimeNotifier
{
    public List<NewListingAvailableEvent> NewListings { get; } = new();

    public List<(ListingUpdatedEvent Payload, Guid DonorId)> ListingUpdates { get; } = new();

    public List<(ListingExpiredEvent Payload, Guid DonorId)> ListingExpirations { get; } = new();

    public List<QualityAlertLoggedEvent> QualityAlerts { get; } = new();

    public List<FoodRedistribution.Application.DTOs.Claims.ClaimStatusUpdatedEvent>
        ClaimStatusUpdates { get; } = new();

    public Task NotifyNewListingAvailable(
        NewListingAvailableEvent payload,
        CancellationToken cancellationToken = default)
    {
        NewListings.Add(payload);
        return Task.CompletedTask;
    }

    public Task NotifyListingUpdated(
        ListingUpdatedEvent payload,
        Guid donorId,
        CancellationToken cancellationToken = default)
    {
        ListingUpdates.Add((payload, donorId));
        return Task.CompletedTask;
    }

    public Task NotifyListingExpired(
        ListingExpiredEvent payload,
        Guid donorId,
        CancellationToken cancellationToken = default)
    {
        ListingExpirations.Add((payload, donorId));
        return Task.CompletedTask;
    }

    public Task NotifyQualityAlertLogged(
        QualityAlertLoggedEvent payload,
        CancellationToken cancellationToken = default)
    {
        QualityAlerts.Add(payload);
        return Task.CompletedTask;
    }

    public Task NotifyClaimStatusUpdated(
        FoodRedistribution.Application.DTOs.Claims.ClaimStatusUpdatedEvent payload,
        Guid claimId,
        CancellationToken cancellationToken = default)
    {
        ClaimStatusUpdates.Add(payload);
        return Task.CompletedTask;
    }
}

/// <summary>Simulates a lost optimistic-concurrency race on <c>SaveChangesAsync</c>.</summary>
internal sealed class ThrowingConcurrencyDbContext : AppDbContext
{
    public ThrowingConcurrencyDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        throw new DbUpdateConcurrencyException("Simulated rowversion conflict.");

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default) =>
        throw new DbUpdateConcurrencyException("Simulated rowversion conflict.");
}
