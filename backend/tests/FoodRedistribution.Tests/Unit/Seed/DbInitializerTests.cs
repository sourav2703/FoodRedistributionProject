using System.Text;
using FluentAssertions;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Infrastructure.Identity;
using FoodRedistribution.Infrastructure.Persistence;
using FoodRedistribution.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace FoodRedistribution.Tests.Unit.Seed;

public class DbInitializerTests : IDisposable
{
    private const string DemoPassword = "unit-test-demo-password";

    private readonly string _storageRoot =
        Path.Combine(Path.GetTempPath(), "foodrescue-seed-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task SeedAsync_IsIdempotent_AndCreatesValidPlaceholderKycFiles()
    {
        var options = TestDb.NewOptions();
        var clock = new FixedDateTimeProvider(new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc));
        var hasher = new BcryptPasswordHasher();
        var storage = new LocalFileStorageService(_storageRoot);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seed:DemoPassword"] = DemoPassword
            })
            .Build();

        await using var db = TestDb.Create(options);
        var seeder = new DbInitializer(db, hasher, storage, clock, configuration);

        (await seeder.SeedAsync()).Should().BeTrue();
        var first = await SnapshotAsync(db);

        (await seeder.SeedAsync()).Should().BeFalse();
        var second = await SnapshotAsync(db);

        second.Should().Be(first);

        first.Users.Should().Be(11);
        first.Listings.Should().Be(10);
        first.Reservations.Should().Be(7);
        first.Documents.Should().Be(10);
        first.AuditLogs.Should().Be(24);

        var donor1 = await db.Users.SingleAsync(u => u.Email == DbInitializer.Donor1Email);
        donor1.HygieneScore.Should().Be(100.0m);
        donor1.VerificationStatus.Should().Be(VerificationStatus.Approved);
        hasher.Verify(DbInitializer.DonorDemoPassword, donor1.PasswordHash).Should().BeTrue();

        var ngo1 = await db.Users.SingleAsync(u => u.Email == DbInitializer.Ngo1Email);
        ngo1.MaxServingCapacity.Should().Be(120);
        ngo1.DistributingAgencyName.Should().Be("Kolkata Hunger Relief Field Team");

        var rejectedNgo = await db.Users.SingleAsync(u => u.Email == DbInitializer.RejectedNgoEmail);
        rejectedNgo.VerificationStatus.Should().Be(VerificationStatus.Rejected);
        rejectedNgo.RejectionReason.Should().Be(DbInitializer.RejectedNgoReason);

        (await db.Users.CountAsync(u => u.VerificationStatus == VerificationStatus.Pending)).Should().Be(4);
        (await db.Users.CountAsync(u => !u.IsActive)).Should().Be(1);

        var listings = await db.FoodListings.ToListAsync();
        listings.Count(l => l.Status == ListingStatus.Available).Should().Be(3);
        listings.Count(l => l.Status == ListingStatus.PartiallyReserved).Should().Be(2);
        listings.Count(l => l.Status == ListingStatus.Reserved).Should().Be(1);
        listings.Count(l => l.Status == ListingStatus.Completed).Should().Be(3);
        listings.Count(l => l.Status == ListingStatus.Expired).Should().Be(1);

        (await db.Reservations.CountAsync(r => r.Status == ReservationStatus.RejectedStale)).Should().Be(1);
        (await db.Reservations.CountAsync(r => r.Status == ReservationStatus.PickedUp)).Should().Be(3);

        var documents = await db.VerificationDocuments.ToListAsync();
        documents.Should().HaveCount(10);
        Directory.GetFiles(_storageRoot).Should().HaveCount(10);

        foreach (var document in documents)
        {
            var path = Path.Combine(_storageRoot, document.StoredFileName);
            File.Exists(path).Should().BeTrue(
                "placeholder KYC files must exist inside App_Data/kyc-documents");

            var bytes = await File.ReadAllBytesAsync(path);
            bytes.Should().NotBeEmpty();
            document.FileSizeBytes.Should().Be(bytes.LongLength);
            document.Sha256Hash.Should().HaveLength(64);

            if (document.ContentType == "application/pdf")
            {
                Encoding.ASCII.GetString(bytes, 0, 8).Should().Be("%PDF-1.4");
            }
            else
            {
                document.ContentType.Should().Be("image/png");
                bytes[0].Should().Be(0x89);
                bytes[1].Should().Be(0x50);
                bytes[2].Should().Be(0x4E);
                bytes[3].Should().Be(0x47);
            }
        }
    }

    private static async Task<SeedSnapshot> SnapshotAsync(AppDbContext db) =>
        new(
            await db.Users.CountAsync(),
            await db.FoodListings.CountAsync(),
            await db.Reservations.CountAsync(),
            await db.VerificationDocuments.CountAsync(),
            await db.AuditLogs.CountAsync());

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_storageRoot))
            {
                Directory.Delete(_storageRoot, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup in a test.
        }
    }

    private sealed record SeedSnapshot(
        int Users,
        int Listings,
        int Reservations,
        int Documents,
        int AuditLogs);
}
