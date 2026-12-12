using FluentAssertions;
using FoodRedistribution.Application.Features.Listings;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Infrastructure.BackgroundJobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoodRedistribution.Tests.Unit.Listings;

public class ListingExpirySweeperTests
{
    private static readonly DateTime Now = new(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Sweep_ExpiresOnlyOverdueLists_AndCancelsUnpickedClaims()
    {
        var options = TestDb.NewOptions();
        var donorId = Guid.NewGuid();
        var ngoId = Guid.NewGuid();

        Guid overdueAvailableId;
        Guid overduePartialId;
        Guid futureId;
        Guid reservationToCancelId;
        Guid pickedUpReservationId;

        await using (var seed = TestDb.Create(options))
        {
            seed.Users.Add(new User
            {
                Id = donorId,
                FullName = "Donor",
                Email = "d@example.test",
                PasswordHash = "x",
                PhoneNumber = "9000000000",
                Role = UserRole.FoodDonor,
                VerificationStatus = VerificationStatus.Approved,
                IsActive = true,
                CreatedAtUtc = Now
            });

            seed.Users.Add(new User
            {
                Id = ngoId,
                FullName = "NGO",
                Email = "n@example.test",
                PasswordHash = "x",
                PhoneNumber = "9000000001",
                Role = UserRole.VerifiedNGO,
                VerificationStatus = VerificationStatus.Approved,
                IsActive = true,
                MaxServingCapacity = 100,
                CreatedAtUtc = Now
            });

            var overdueAvailable = NewListing(donorId, Now.AddHours(-2), 10, ListingStatus.Available);
            var overduePartial = NewListing(donorId, Now.AddHours(-1), 5, ListingStatus.PartiallyReserved);
            var future = NewListing(donorId, Now.AddHours(2), 8, ListingStatus.Available);
            var alreadyExpired = NewListing(donorId, Now.AddHours(-3), 4, ListingStatus.Expired);

            overdueAvailableId = overdueAvailable.Id;
            overduePartialId = overduePartial.Id;
            futureId = future.Id;

            seed.FoodListings.AddRange(overdueAvailable, overduePartial, future, alreadyExpired);
            await seed.SaveChangesAsync();

            var reserved = new Reservation
            {
                ListingId = overduePartial.Id,
                NgoId = ngoId,
                ClaimedServings = 5,
                AssignedVolunteerName = "Volunteer A",
                PickupOtpCode = "123456",
                Status = ReservationStatus.Reserved,
                ClaimedAtUtc = Now.AddHours(-1),
                CreatedAtUtc = Now.AddHours(-1)
            };

            var pickedUp = new Reservation
            {
                ListingId = overduePartial.Id,
                NgoId = ngoId,
                ClaimedServings = 0,
                AssignedVolunteerName = "Volunteer B",
                PickupOtpCode = "654321",
                Status = ReservationStatus.PickedUp,
                FreshnessVerified = true,
                ClaimedAtUtc = Now.AddHours(-2),
                CompletedAtUtc = Now.AddHours(-2),
                CreatedAtUtc = Now.AddHours(-2)
            };

            reservationToCancelId = reserved.Id;
            pickedUpReservationId = pickedUp.Id;

            seed.Reservations.AddRange(reserved, pickedUp);
            await seed.SaveChangesAsync();
        }

        var notifier = new RecordingRealTimeNotifier();

        await using (var db = TestDb.Create(options))
        {
            var sweeper = new ListingExpirySweeper(
                db,
                new FixedDateTimeProvider(Now),
                notifier);

            var expiredCount = await sweeper.SweepAsync();

            expiredCount.Should().Be(2);
        }

        await using (var verify = TestDb.Create(options))
        {
            var overdueAvailable = await verify.FoodListings.SingleAsync(l => l.Id == overdueAvailableId);
            var overduePartial = await verify.FoodListings.SingleAsync(l => l.Id == overduePartialId);
            var future = await verify.FoodListings.SingleAsync(l => l.Id == futureId);

            overdueAvailable.Status.Should().Be(ListingStatus.Expired);
            overduePartial.Status.Should().Be(ListingStatus.Expired);
            future.Status.Should().Be(ListingStatus.Available);

            (await verify.Reservations.SingleAsync(r => r.Id == reservationToCancelId))
                .Status.Should().Be(ReservationStatus.Cancelled);

            // A claim that was already picked up is never rewritten.
            (await verify.Reservations.SingleAsync(r => r.Id == pickedUpReservationId))
                .Status.Should().Be(ReservationStatus.PickedUp);

            // Servings are not restored on expiry.
            overduePartial.RemainingServings.Should().Be(5);

            (await verify.AuditLogs.CountAsync(a => a.Action == "ListingExpired"))
                .Should().Be(2);
        }

        notifier.ListingExpirations.Should().HaveCount(2);
        notifier.ListingExpirations.Should().OnlyContain(e =>
            e.Payload.ExpiredAtUtc == Now && e.DonorId == donorId);
    }

    [Fact]
    public async Task Sweep_IsIdempotent_WhenNothingIsDue()
    {
        var options = TestDb.NewOptions();
        var donorId = Guid.NewGuid();

        await using (var seed = TestDb.Create(options))
        {
            seed.FoodListings.Add(NewListing(donorId, Now.AddHours(2), 10, ListingStatus.Available));
            await seed.SaveChangesAsync();
        }

        var notifier = new RecordingRealTimeNotifier();

        await using (var db = TestDb.Create(options))
        {
            var sweeper = new ListingExpirySweeper(db, new FixedDateTimeProvider(Now), notifier);

            (await sweeper.SweepAsync()).Should().Be(0);
            (await sweeper.SweepAsync()).Should().Be(0);
        }

        notifier.ListingExpirations.Should().BeEmpty();
    }

    [Fact]
    public async Task BackgroundService_SweepDelegate_ExpiresOverdueRows()
    {
        var options = TestDb.NewOptions();
        var notifier = new RecordingRealTimeNotifier();
        var donorId = Guid.NewGuid();

        await using (var seed = TestDb.Create(options))
        {
            seed.FoodListings.Add(NewListing(donorId, Now.AddMinutes(-5), 12, ListingStatus.Available));
            await seed.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        services.AddSingleton<IApplicationDbContextAdapter>(new ApplicationDbContextAdapter(options));
        services.AddScoped<FoodRedistribution.Application.Common.Interfaces.IDateTimeProvider>(
            _ => new FixedDateTimeProvider(Now));
        services.AddSingleton<FoodRedistribution.Application.Common.Interfaces.IRealTimeNotifier>(notifier);
        services.AddScoped<ListingExpirySweeper>(sp => new ListingExpirySweeper(
            sp.GetRequiredService<IApplicationDbContextAdapter>().CreateContext(),
            sp.GetRequiredService<FoodRedistribution.Application.Common.Interfaces.IDateTimeProvider>(),
            sp.GetRequiredService<FoodRedistribution.Application.Common.Interfaces.IRealTimeNotifier>()));

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var hosted = new ListingExpiryBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ListingExpiryBackgroundService>.Instance);

        var expired = await hosted.SweepExpiredListingsAsync();

        expired.Should().Be(1);
        notifier.ListingExpirations.Should().HaveCount(1);
    }

    private static FoodListing NewListing(
        Guid donorId,
        DateTime expiresAtUtc,
        int remaining,
        ListingStatus status) =>
        new()
        {
            DonorId = donorId,
            Title = "Surplus",
            Description = "Surplus food",
            FoodCategory = FoodCategory.CookedMeals,
            TotalServings = remaining,
            RemainingServings = remaining,
            StorageCondition = StorageCondition.HotPacked,
            HygieneConfirmed = true,
            PreparedAtUtc = expiresAtUtc.AddHours(-2),
            ExpiresAtUtc = expiresAtUtc,
            PickupAddress = "Kolkata",
            Latitude = 22.5867,
            Longitude = 88.4172,
            Status = status,
            CreatedAtUtc = expiresAtUtc.AddHours(-2)
        };

    /// <summary>Minimal adapter so the background-service test can share one InMemory store.</summary>
    private interface IApplicationDbContextAdapter : IDisposable
    {
        FoodRedistribution.Application.Common.Interfaces.IApplicationDbContext CreateContext();
    }

    private sealed class ApplicationDbContextAdapter : IApplicationDbContextAdapter
    {
        private readonly DbContextOptions<FoodRedistribution.Infrastructure.Persistence.AppDbContext> _options;

        public ApplicationDbContextAdapter(
            DbContextOptions<FoodRedistribution.Infrastructure.Persistence.AppDbContext> options)
        {
            _options = options;
        }

        public FoodRedistribution.Application.Common.Interfaces.IApplicationDbContext CreateContext() =>
            TestDb.Create(_options);

        public void Dispose()
        {
        }
    }
}
