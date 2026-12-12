using FluentAssertions;
using FoodRedistribution.Application.DTOs.Reservations;
using FoodRedistribution.Application.Features.Reservations;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Domain.Exceptions;
using FoodRedistribution.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Tests.Unit.Reservations;

public class ReservationServiceTests
{
    private static readonly DateTime Now = new(2026, 2, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Claim_SplitsServingsAcrossNgos_AndTracksListingStatus()
    {
        var options = TestDb.NewOptions();
        var seed = await SeedAsync(options, totalServings: 200);
        var notifier = new RecordingRealTimeNotifier();

        await using var db = TestDb.Create(options);
        var service = new ReservationService(
            db,
            new StubOtpGenerator("111111", "222222"),
            notifier,
            new FixedDateTimeProvider(Now));

        var first = await service.ClaimAsync(
            seed.ListingId,
            seed.Ngo1Id,
            new ClaimListingRequest { RequestedServings = 80, AssignedVolunteerName = "Volunteer One" },
            null);

        first.ClaimedServings.Should().Be(80);
        first.Status.Should().Be(ReservationStatus.Reserved);
        first.PickupOtpCode.Should().Be("111111");

        var listing = await db.FoodListings.SingleAsync(l => l.Id == seed.ListingId);
        listing.RemainingServings.Should().Be(120);
        listing.Status.Should().Be(ListingStatus.PartiallyReserved);

        var second = await service.ClaimAsync(
            seed.ListingId,
            seed.Ngo2Id,
            new ClaimListingRequest { RequestedServings = 120, AssignedVolunteerName = "Volunteer Two" },
            null);

        second.ClaimedServings.Should().Be(120);
        listing = await db.FoodListings.SingleAsync(l => l.Id == seed.ListingId);
        listing.RemainingServings.Should().Be(0);
        listing.Status.Should().Be(ListingStatus.Reserved);

        notifier.ListingUpdates.Should().HaveCount(2);
        notifier.ListingUpdates.Should().OnlyContain(u => u.DonorId == seed.DonorId);
    }

    [Fact]
    public async Task Claim_RequestingMoreThanNgoCapacity_ThrowsOverCapacityConflict()
    {
        var options = TestDb.NewOptions();
        var seed = await SeedAsync(options, totalServings: 100);

        await using var db = TestDb.Create(options);
        var service = new ReservationService(
            db,
            new StubOtpGenerator("123456"),
            new RecordingRealTimeNotifier(),
            new FixedDateTimeProvider(Now));

        db.Users.Single(u => u.Id == seed.Ngo1Id).MaxServingCapacity = 30;
        await db.SaveChangesAsync();

        var act = () => service.ClaimAsync(
            seed.ListingId,
            seed.Ngo1Id,
            new ClaimListingRequest { RequestedServings = 40, AssignedVolunteerName = "Volunteer" },
            null);

        (await act.Should().ThrowAsync<ConflictException>())
            .Which.Code.Should().Be("LISTING_OVER_CAPACITY");
    }

    [Fact]
    public async Task Claim_RequestingMoreThanRemaining_ThrowsInsufficientServingsConflict()
    {
        var options = TestDb.NewOptions();
        var seed = await SeedAsync(options, totalServings: 10);

        await using var db = TestDb.Create(options);
        var service = new ReservationService(
            db,
            new StubOtpGenerator("123456"),
            new RecordingRealTimeNotifier(),
            new FixedDateTimeProvider(Now));

        var act = () => service.ClaimAsync(
            seed.ListingId,
            seed.Ngo1Id,
            new ClaimListingRequest { RequestedServings = 20, AssignedVolunteerName = "Volunteer" },
            null);

        (await act.Should().ThrowAsync<ConflictException>())
            .Which.Code.Should().Be("LISTING_INSUFFICIENT_SERVINGS");
    }

    [Fact]
    public async Task Claim_WhenRowVersionIsLost_ThrowsConcurrencyConflict_AndPersistsNothing()
    {
        var options = TestDb.NewOptions();
        var seed = await SeedAsync(options, totalServings: 100);

        await using (var db = new ThrowingConcurrencyDbContext(options))
        {
            var service = new ReservationService(
                db,
                new StubOtpGenerator("123456"),
                new RecordingRealTimeNotifier(),
                new FixedDateTimeProvider(Now));

            var act = () => service.ClaimAsync(
                seed.ListingId,
                seed.Ngo1Id,
                new ClaimListingRequest { RequestedServings = 10, AssignedVolunteerName = "Volunteer" },
                null);

            await act.Should().ThrowAsync<ConcurrencyConflictException>();
        }

        await using var verify = TestDb.Create(options);
        (await verify.Reservations.CountAsync()).Should().Be(0);

        var listing = await verify.FoodListings.SingleAsync(l => l.Id == seed.ListingId);
        listing.RemainingServings.Should().Be(100);
        listing.Status.Should().Be(ListingStatus.Available);
    }

    private static async Task<(Guid DonorId, Guid Ngo1Id, Guid Ngo2Id, Guid ListingId)> SeedAsync(
        DbContextOptions<AppDbContext> options,
        int totalServings,
        int ngoCapacity = 150)
    {
        await using var db = TestDb.Create(options);

        var donor = NewUser(UserRole.FoodDonor, "donor");
        var ngo1 = NewUser(UserRole.VerifiedNGO, "ngo1", ngoCapacity);
        var ngo2 = NewUser(UserRole.VerifiedNGO, "ngo2", ngoCapacity);

        var listing = new FoodListing
        {
            DonorId = donor.Id,
            Title = "Surplus thali",
            Description = "Freshly cooked surplus meals.",
            FoodCategory = FoodCategory.CookedMeals,
            TotalServings = totalServings,
            RemainingServings = totalServings,
            StorageCondition = StorageCondition.HotPacked,
            HygieneConfirmed = true,
            PreparedAtUtc = Now.AddHours(-1),
            ExpiresAtUtc = Now.AddHours(3),
            PickupAddress = "Salt Lake Sector V, Kolkata",
            Latitude = 22.5867,
            Longitude = 88.4172,
            Status = ListingStatus.Available,
            CreatedAtUtc = Now.AddHours(-1)
        };

        db.Users.AddRange(donor, ngo1, ngo2);
        db.FoodListings.Add(listing);
        await db.SaveChangesAsync();

        return (donor.Id, ngo1.Id, ngo2.Id, listing.Id);
    }

    private static User NewUser(UserRole role, string prefix, int? capacity = null) =>
        new()
        {
            FullName = $"{prefix} user",
            Email = $"{prefix}-{Guid.NewGuid():N}@example.test",
            PasswordHash = "hash",
            PhoneNumber = "9000000000",
            Role = role,
            VerificationStatus = VerificationStatus.Approved,
            IsActive = true,
            MaxServingCapacity = capacity,
            DistributingAgencyName = role == UserRole.VerifiedNGO ? "Test Agency" : null,
            CreatedAtUtc = Now
        };
}
