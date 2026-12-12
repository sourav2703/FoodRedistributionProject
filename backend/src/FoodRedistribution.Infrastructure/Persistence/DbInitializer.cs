using System.Text;
using FoodRedistribution.Application.Common.Auditing;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace FoodRedistribution.Infrastructure.Persistence;

/// <summary>
/// Development-only, idempotent demo data set: realistic Kolkata accounts, placeholder KYC
/// documents, listings, split claims, OTP handovers, a stale rejection and an audit history so
/// every admin/donor/NGO screen is populated on a fresh database. Running it twice is a no-op.
/// Demo passwords are read from user-secrets/environment (<c>Seed:*Password</c>), never source.
/// </summary>
public class DbInitializer
{
    public const string AdminEmail = "admin@foodrescue.local";
    public const string Donor1Email = "donor1@foodrescue.local";
    public const string Donor2Email = "donor2@foodrescue.local";
    public const string Ngo1Email = "ngo1@foodrescue.local";
    public const string Ngo2Email = "ngo2@foodrescue.local";
    public const string PendingDonor1Email = "pendingdonor1@foodrescue.local";
    public const string PendingDonor2Email = "pendingdonor2@foodrescue.local";
    public const string PendingNgo1Email = "pendingngo1@foodrescue.local";
    public const string PendingNgo2Email = "pendingngo2@foodrescue.local";
    public const string RejectedNgoEmail = "rejectedngo@foodrescue.local";
    public const string DeactivatedDonorEmail = "deactivateddonor@foodrescue.local";

    public const string RejectedNgoReason = "Uploaded registration document is blurry";

    private static readonly byte[] OnePixelPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private readonly AppDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IFileStorageService _fileStorage;
    private readonly IDateTimeProvider _clock;
    private readonly IConfiguration _configuration;

    public DbInitializer(
        AppDbContext db,
        IPasswordHasher passwordHasher,
        IFileStorageService fileStorage,
        IDateTimeProvider clock,
        IConfiguration configuration)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _fileStorage = fileStorage;
        _clock = clock;
        _configuration = configuration;
    }

    /// <returns><c>true</c> when demo data was created; <c>false</c> when it already existed.</returns>
    public async Task<bool> SeedAsync(CancellationToken cancellationToken = default)
    {
        var alreadySeeded =
            await _db.Users.AnyAsync(u => u.Email == Donor1Email, cancellationToken)
            && await _db.FoodListings.AnyAsync(cancellationToken);

        if (alreadySeeded)
        {
            return false;
        }

        var now = _clock.UtcNow;
        var adminPassword = RequirePassword("Admin");
        var donorPassword = RequirePassword("Donor");
        var ngoPassword = RequirePassword("Ngo");

        var admin = await EnsureUserAsync(
            AdminEmail,
            () => BuildAdmin(adminPassword),
            cancellationToken);

        var donor1 = await EnsureUserAsync(
            Donor1Email,
            () => BuildDonor(
                "Salt Lake Grand Banquet",
                Donor1Email,
                donorPassword,
                admin.Id,
                "10024051000021",
                "19AABCU9603R1ZM",
                5.0m,
                22.5867,
                88.4172,
                now.AddDays(-10)),
            cancellationToken);

        var donor2 = await EnsureUserAsync(
            Donor2Email,
            () => BuildDonor(
                "Park Street Heritage Kitchen",
                Donor2Email,
                donorPassword,
                admin.Id,
                "10024051000022",
                "19AAACR5055K1Z5",
                4.5m,
                22.5535,
                88.3520,
                now.AddDays(-9)),
            cancellationToken);

        var ngo1 = await EnsureUserAsync(
            Ngo1Email,
            () => BuildNgo(
                "Kolkata Hunger Relief Foundation",
                Ngo1Email,
                ngoPassword,
                admin.Id,
                "WB/2024/0123456",
                "Kolkata Hunger Relief Field Team",
                120,
                22.5800,
                88.4150,
                now.AddDays(-8)),
            cancellationToken);

        var ngo2 = await EnsureUserAsync(
            Ngo2Email,
            () => BuildNgo(
                "Bengal Community Kitchen Network",
                Ngo2Email,
                ngoPassword,
                admin.Id,
                "WB/2023/0987654",
                "Bengal Community Kitchen Network",
                80,
                22.5500,
                88.3600,
                now.AddDays(-7)),
            cancellationToken);

        var pendingDonor1 = await EnsureUserAsync(
            PendingDonor1Email,
            () => BuildPendingDonor(
                "Ballygunge Catering Collective",
                PendingDonor1Email,
                donorPassword,
                now,
                "10024051000031",
                22.5240,
                88.3650),
            cancellationToken);

        var pendingDonor2 = await EnsureUserAsync(
            PendingDonor2Email,
            () => BuildPendingDonor(
                "New Town Cloud Kitchen",
                PendingDonor2Email,
                donorPassword,
                now,
                "10024051000032",
                22.5800,
                88.4600),
            cancellationToken);

        var pendingNgo1 = await EnsureUserAsync(
            PendingNgo1Email,
            () => BuildPendingNgo(
                "Howrah Food Bridge Trust",
                PendingNgo1Email,
                ngoPassword,
                now,
                "WB/2024/0456789",
                "Howrah Food Bridge Volunteers",
                60,
                22.5839,
                88.3425),
            cancellationToken);

        var pendingNgo2 = await EnsureUserAsync(
            PendingNgo2Email,
            () => BuildPendingNgo(
                "Salt Lake Sunday Soup Kitchen",
                PendingNgo2Email,
                ngoPassword,
                now,
                "WB/2024/0567890",
                "Salt Lake Sunday Soup Kitchen",
                45,
                22.5900,
                88.4000),
            cancellationToken);

        var rejectedNgo = await EnsureUserAsync(
            RejectedNgoEmail,
            () => BuildRejectedNgo(ngoPassword, now, admin.Id),
            cancellationToken);

        var deactivatedDonor = await EnsureUserAsync(
            DeactivatedDonorEmail,
            () => BuildDeactivatedDonor(donorPassword, now, admin.Id),
            cancellationToken);

        await AddPlaceholderDocumentsAsync(pendingDonor1, now, cancellationToken);
        await AddPlaceholderDocumentsAsync(pendingDonor2, now, cancellationToken);
        await AddPlaceholderDocumentsAsync(pendingNgo1, now, cancellationToken);
        await AddPlaceholderDocumentsAsync(pendingNgo2, now, cancellationToken);
        await AddPlaceholderDocumentsAsync(rejectedNgo, now, cancellationToken);

        var listings = BuildListings(now, donor1, donor2);
        foreach (var listing in listings)
        {
            _db.FoodListings.Add(listing);
        }

        var reservations = BuildReservations(now, listings, ngo1, ngo2);
        foreach (var reservation in reservations)
        {
            _db.Reservations.Add(reservation);
        }

        foreach (var log in BuildAuditLogs(
                     now,
                     admin,
                     donor1,
                     donor2,
                     ngo1,
                     ngo2,
                     pendingDonor1,
                     pendingDonor2,
                     pendingNgo1,
                     pendingNgo2,
                     rejectedNgo,
                     deactivatedDonor,
                     listings,
                     reservations))
        {
            _db.AuditLogs.Add(log);
        }

        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// Reads <c>Seed:{key}Password</c>, falling back to the legacy shared
    /// <c>Seed:DemoPassword</c>. Missing configuration aborts a fresh Development seed loudly.
    /// </summary>
    private string RequirePassword(string key)
    {
        var value = _configuration[$"Seed:{key}Password"];
        if (string.IsNullOrWhiteSpace(value))
        {
            value = _configuration["Seed:DemoPassword"];
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException(
                $"Seed:{key}Password (or Seed:DemoPassword) must be configured before demo data can be seeded.");
        }

        return value;
    }

    private async Task<User> EnsureUserAsync(
        string email,
        Func<User> create,
        CancellationToken cancellationToken)
    {
        var existing = await _db.Users.SingleOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var user = create();
        _db.Users.Add(user);
        return user;
    }

    private User BuildAdmin(string password) => new()
    {
        FullName = "Kolkata Food Rescue Administrator",
        Email = AdminEmail,
        PasswordHash = _passwordHasher.Hash(password),
        PhoneNumber = "+919810000001",
        Role = UserRole.Admin,
        VerificationStatus = VerificationStatus.Approved,
        HygieneScore = 100m,
        IsActive = true,
        Latitude = 22.5726,
        Longitude = 88.3639,
        CreatedAtUtc = _clock.UtcNow.AddDays(-30)
    };

    private User BuildDonor(
        string fullName,
        string email,
        string password,
        Guid adminId,
        string fssai,
        string gst,
        decimal hygieneScore,
        double latitude,
        double longitude,
        DateTime approvedAtUtc) => new()
    {
        FullName = fullName,
        Email = email,
        PasswordHash = _passwordHasher.Hash(password),
        PhoneNumber = email == Donor1Email ? "+919830000002" : "+919830000003",
        Role = UserRole.FoodDonor,
        VerificationStatus = VerificationStatus.Approved,
        FssaiLicenseNumber = fssai,
        TradeOrGstNumber = gst,
        HygieneScore = hygieneScore,
        IsActive = true,
        Latitude = latitude,
        Longitude = longitude,
        ReviewedByAdminId = adminId,
        ReviewedAtUtc = approvedAtUtc,
        CreatedAtUtc = approvedAtUtc.AddHours(-2)
    };

    private User BuildNgo(
        string fullName,
        string email,
        string password,
        Guid adminId,
        string registrationNumber,
        string agencyName,
        int maxServingCapacity,
        double latitude,
        double longitude,
        DateTime approvedAtUtc) => new()
    {
        FullName = fullName,
        Email = email,
        PasswordHash = _passwordHasher.Hash(password),
        PhoneNumber = email == Ngo1Email ? "+919830000004" : "+919830000005",
        Role = UserRole.VerifiedNGO,
        VerificationStatus = VerificationStatus.Approved,
        NgoRegistrationNumber = registrationNumber,
        DistributingAgencyName = agencyName,
        MaxServingCapacity = maxServingCapacity,
        HygieneScore = 100m,
        IsActive = true,
        Latitude = latitude,
        Longitude = longitude,
        ReviewedByAdminId = adminId,
        ReviewedAtUtc = approvedAtUtc,
        CreatedAtUtc = approvedAtUtc.AddHours(-3)
    };

    private User BuildPendingDonor(
        string fullName,
        string email,
        string password,
        DateTime now,
        string fssai,
        double latitude,
        double longitude) => new()
    {
        FullName = fullName,
        Email = email,
        PasswordHash = _passwordHasher.Hash(password),
        PhoneNumber = "+919830000006",
        Role = UserRole.FoodDonor,
        VerificationStatus = VerificationStatus.Pending,
        FssaiLicenseNumber = fssai,
        TradeOrGstNumber = "19AABCU9603RXZK",
        HygieneScore = 100m,
        IsActive = true,
        Latitude = latitude,
        Longitude = longitude,
        CreatedAtUtc = now.AddDays(-2)
    };

    private User BuildPendingNgo(
        string fullName,
        string email,
        string password,
        DateTime now,
        string registrationNumber,
        string agencyName,
        int maxServingCapacity,
        double latitude,
        double longitude) => new()
    {
        FullName = fullName,
        Email = email,
        PasswordHash = _passwordHasher.Hash(password),
        PhoneNumber = "+919830000007",
        Role = UserRole.VerifiedNGO,
        VerificationStatus = VerificationStatus.Pending,
        NgoRegistrationNumber = registrationNumber,
        DistributingAgencyName = agencyName,
        MaxServingCapacity = maxServingCapacity,
        HygieneScore = 100m,
        IsActive = true,
        Latitude = latitude,
        Longitude = longitude,
        CreatedAtUtc = now.AddDays(-1)
    };

    private User BuildRejectedNgo(string password, DateTime now, Guid adminId) => new()
    {
        FullName = "Behala Care Alliance",
        Email = RejectedNgoEmail,
        PasswordHash = _passwordHasher.Hash(password),
        PhoneNumber = "+919830000008",
        Role = UserRole.VerifiedNGO,
        VerificationStatus = VerificationStatus.Rejected,
        NgoRegistrationNumber = "WB/2024/0777888",
        DistributingAgencyName = "Behala Care Alliance",
        MaxServingCapacity = 50,
        HygieneScore = 100m,
        IsActive = true,
        Latitude = 22.4980,
        Longitude = 88.3150,
        RejectionReason = RejectedNgoReason,
        ReviewedByAdminId = adminId,
        ReviewedAtUtc = now.AddDays(-4),
        CreatedAtUtc = now.AddDays(-5)
    };

    private User BuildDeactivatedDonor(string password, DateTime now, Guid adminId) => new()
    {
        FullName = "Gariahat Sweets & Snacks",
        Email = DeactivatedDonorEmail,
        PasswordHash = _passwordHasher.Hash(password),
        PhoneNumber = "+919830000009",
        Role = UserRole.FoodDonor,
        VerificationStatus = VerificationStatus.Approved,
        FssaiLicenseNumber = "10024051000044",
        TradeOrGstNumber = "19AABCU9603RXZL",
        HygieneScore = 100m,
        IsActive = false,
        Latitude = 22.5170,
        Longitude = 88.3660,
        ReviewedByAdminId = adminId,
        ReviewedAtUtc = now.AddDays(-12),
        CreatedAtUtc = now.AddDays(-13)
    };

    private async Task AddPlaceholderDocumentsAsync(
        User user,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (user.VerificationStatus is not (VerificationStatus.Pending or VerificationStatus.Rejected))
        {
            return;
        }

        var isNgo = user.Role == UserRole.VerifiedNGO;
        var primaryName = isNgo ? "ngo-registration.pdf" : "fssai-license.pdf";
        var secondaryName = isNgo ? "darpan-certificate.png" : "shop-establishment.png";

        _db.VerificationDocuments.Add(await CreateDocumentAsync(
            user,
            primaryName,
            "application/pdf",
            CreateMinimalPdf($"{user.FullName} - {Path.GetFileNameWithoutExtension(primaryName)}"),
            now.AddDays(-2),
            cancellationToken));

        _db.VerificationDocuments.Add(await CreateDocumentAsync(
            user,
            secondaryName,
            "image/png",
            OnePixelPng,
            now.AddDays(-2).AddMinutes(5),
            cancellationToken));
    }

    private async Task<VerificationDocument> CreateDocumentAsync(
        User user,
        string originalFileName,
        string contentType,
        byte[] content,
        DateTime createdAtUtc,
        CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(content, writable: false);
        var stored = await _fileStorage.SaveAsync(
            originalFileName,
            contentType,
            stream,
            cancellationToken);

        return new VerificationDocument
        {
            UserId = user.Id,
            OriginalFileName = originalFileName,
            StoredFileName = stored.StoredFileName,
            ContentType = stored.ContentType,
            FileSizeBytes = stored.FileSizeBytes,
            Sha256Hash = stored.Sha256Hash,
            CreatedAtUtc = createdAtUtc
        };
    }

    private static List<FoodListing> BuildListings(
        DateTime now,
        User donor1,
        User donor2) =>
        new()
        {
            NewListing(
                donor1,
                "Salt Lake Sector V Banquet Surplus",
                "Freshly prepared pulao, paneer curry and mishti doi from an evening banquet.",
                FoodCategory.CookedMeals,
                120,
                120,
                StorageCondition.HotPacked,
                now.AddHours(-1),
                now.AddHours(3),
                "Grand Banquet Hall, Salt Lake Sector V, Kolkata 700091",
                22.5867,
                88.4172,
                ListingStatus.Available,
                now.AddHours(-1)),
            NewListing(
                donor2,
                "Park Street Bakery Evening Surplus",
                "Assorted artisan breads, croissants and pastries baked this afternoon.",
                FoodCategory.Bakery,
                60,
                60,
                StorageCondition.Ambient,
                now.AddHours(-2),
                now.AddHours(4),
                "Heritage Kitchen, Park Street, Kolkata 700016",
                22.5535,
                88.3520,
                ListingStatus.Available,
                now.AddHours(-2)),
            NewListing(
                donor1,
                "New Town Corporate Veg Thali Catering",
                "Bulk vegetarian thalis with rice, dal, seasonal vegetables and chapati.",
                FoodCategory.CookedMeals,
                200,
                120,
                StorageCondition.HotPacked,
                now.AddMinutes(-90),
                now.AddHours(5),
                "Tech Park Cafeteria, New Town, Kolkata 700160",
                22.5800,
                88.4600,
                ListingStatus.PartiallyReserved,
                now.AddMinutes(-90)),
            NewListing(
                donor2,
                "Ballygunge Biryani Bulk Batch",
                "Chicken biryani, raita and salad packed for community distribution.",
                FoodCategory.CookedMeals,
                100,
                60,
                StorageCondition.HotPacked,
                now.AddHours(-1),
                now.AddMinutes(150),
                "Community Hall, Ballygunge, Kolkata 700019",
                22.5240,
                88.3650,
                ListingStatus.PartiallyReserved,
                now.AddHours(-1)),
            NewListing(
                donor1,
                "Behala Fresh Produce Crates",
                "Refrigerated crates of seasonal vegetables and fruit from the wholesale market.",
                FoodCategory.RawProduce,
                80,
                0,
                StorageCondition.Refrigerated,
                now.AddHours(-3),
                now.AddHours(6),
                "Wholesale Market, Behala, Kolkata 700034",
                22.4980,
                88.3150,
                ListingStatus.Reserved,
                now.AddHours(-3)),
            new FoodListing
            {
                DonorId = donor2.Id,
                Title = "Gariahat Evening Snack Boxes",
                Description = "Packed kachori, sandesh and tea-time snacks from the evening counter.",
                FoodCategory = FoodCategory.CookedMeals,
                TotalServings = 50,
                RemainingServings = 0,
                StorageCondition = StorageCondition.HotPacked,
                HygieneConfirmed = true,
                PreparedAtUtc = now.AddHours(-8),
                ExpiresAtUtc = now.AddHours(-3),
                PickupAddress = "Sweet Shop, Gariahat, Kolkata 700019",
                Latitude = 22.5170,
                Longitude = 88.3660,
                Status = ListingStatus.Completed,
                CreatedAtUtc = now.AddHours(-8),
                UpdatedAtUtc = now.AddHours(-6)
            },
            new FoodListing
            {
                DonorId = donor1.Id,
                Title = "Howrah Bakery Surplus Bread",
                Description = "Surplus sandwich loaves and buns collected after the morning bake.",
                FoodCategory = FoodCategory.Bakery,
                TotalServings = 90,
                RemainingServings = 0,
                StorageCondition = StorageCondition.Ambient,
                HygieneConfirmed = true,
                PreparedAtUtc = now.AddHours(-12),
                ExpiresAtUtc = now.AddHours(-6),
                PickupAddress = "Bakery Unit, Howrah, Kolkata 711101",
                Latitude = 22.5839,
                Longitude = 88.3425,
                Status = ListingStatus.Completed,
                CreatedAtUtc = now.AddHours(-12),
                UpdatedAtUtc = now.AddHours(-7)
            },
            new FoodListing
            {
                DonorId = donor1.Id,
                Title = "Esplanade Rice & Dal Community Meal",
                Description = "Community meal batch that reached its safe holding window before pickup.",
                FoodCategory = FoodCategory.CookedMeals,
                TotalServings = 70,
                RemainingServings = 70,
                StorageCondition = StorageCondition.HotPacked,
                HygieneConfirmed = true,
                PreparedAtUtc = now.AddHours(-12),
                ExpiresAtUtc = now.AddHours(-2),
                PickupAddress = "Community Center, Esplanade, Kolkata 700069",
                Latitude = 22.5600,
                Longitude = 88.3500,
                Status = ListingStatus.Expired,
                CreatedAtUtc = now.AddHours(-12),
                UpdatedAtUtc = now.AddHours(-2)
            },
            new FoodListing
            {
                DonorId = donor2.Id,
                Title = "Dum Dum Packaged Snacks Drive",
                Description = "Sealed snack packs and juice cartons distributed during a community drive.",
                FoodCategory = FoodCategory.Packaged,
                TotalServings = 100,
                RemainingServings = 0,
                StorageCondition = StorageCondition.Ambient,
                HygieneConfirmed = true,
                PreparedAtUtc = now.AddHours(-9),
                ExpiresAtUtc = now.AddHours(-4),
                PickupAddress = "Distribution Point, Dum Dum, Kolkata 700028",
                Latitude = 22.6200,
                Longitude = 88.4300,
                Status = ListingStatus.Completed,
                CreatedAtUtc = now.AddHours(-9),
                UpdatedAtUtc = now.AddHours(-4)
            },
            NewListing(
                donor1,
                "Alipore Sunday Brunch Surplus",
                "Brunch buffet surplus including sandwiches, cutlets and fresh fruit bowls.",
                FoodCategory.CookedMeals,
                110,
                110,
                StorageCondition.HotPacked,
                now.AddMinutes(-30),
                now.AddHours(2),
                "Club Kitchen, Alipore, Kolkata 700027",
                22.5330,
                88.3320,
                ListingStatus.Available,
                now.AddMinutes(-30))
        };

    private static FoodListing NewListing(
        User donor,
        string title,
        string description,
        FoodCategory category,
        int totalServings,
        int remainingServings,
        StorageCondition storageCondition,
        DateTime preparedAtUtc,
        DateTime expiresAtUtc,
        string pickupAddress,
        double latitude,
        double longitude,
        ListingStatus status,
        DateTime createdAtUtc) => new()
    {
        DonorId = donor.Id,
        Title = title,
        Description = description,
        FoodCategory = category,
        TotalServings = totalServings,
        RemainingServings = remainingServings,
        StorageCondition = storageCondition,
        HygieneConfirmed = true,
        PreparedAtUtc = preparedAtUtc,
        ExpiresAtUtc = expiresAtUtc,
        PickupAddress = pickupAddress,
        Latitude = latitude,
        Longitude = longitude,
        Status = status,
        CreatedAtUtc = createdAtUtc,
        UpdatedAtUtc = status is ListingStatus.Available ? null : createdAtUtc.AddMinutes(30)
    };

    private static List<Reservation> BuildReservations(
        DateTime now,
        List<FoodListing> listings,
        User ngo1,
        User ngo2) =>
        new()
        {
            new Reservation
            {
                ListingId = listings[2].Id,
                NgoId = ngo1.Id,
                ClaimedServings = 80,
                AssignedVolunteerName = "Arindam Sen",
                PickupOtpCode = "314159",
                Status = ReservationStatus.Reserved,
                ClaimedAtUtc = now.AddMinutes(-50),
                CreatedAtUtc = now.AddMinutes(-50)
            },
            new Reservation
            {
                ListingId = listings[3].Id,
                NgoId = ngo2.Id,
                ClaimedServings = 40,
                AssignedVolunteerName = "Priyanka Ghosh",
                PickupOtpCode = "271828",
                Status = ReservationStatus.Reserved,
                ClaimedAtUtc = now.AddMinutes(-40),
                CreatedAtUtc = now.AddMinutes(-40)
            },
            new Reservation
            {
                ListingId = listings[4].Id,
                NgoId = ngo2.Id,
                ClaimedServings = 80,
                AssignedVolunteerName = "Sourav Dutta",
                PickupOtpCode = "161803",
                Status = ReservationStatus.Reserved,
                ClaimedAtUtc = now.AddHours(-2),
                CreatedAtUtc = now.AddHours(-2)
            },
            CompletedReservation(
                listings[5].Id,
                ngo1.Id,
                50,
                "Moumita Roy",
                "602214",
                ReservationStatus.PickedUp,
                now.AddHours(-7),
                now.AddHours(-6)),
            CompletedReservation(
                listings[6].Id,
                ngo2.Id,
                90,
                "Rahul Banerjee",
                "141421",
                ReservationStatus.PickedUp,
                now.AddHours(-8),
                now.AddHours(-7)),
            CompletedReservation(
                listings[8].Id,
                ngo1.Id,
                60,
                "Debjani Chatterjee",
                "173205",
                ReservationStatus.PickedUp,
                now.AddHours(-6),
                now.AddHours(-5)),
            new Reservation
            {
                ListingId = listings[8].Id,
                NgoId = ngo2.Id,
                ClaimedServings = 40,
                AssignedVolunteerName = "Tanmoy Das",
                PickupOtpCode = "223606",
                Status = ReservationStatus.RejectedStale,
                FreshnessVerified = false,
                QualityRemarks =
                    "Packaging was torn and the food had cooled below the safe holding temperature.",
                ClaimedAtUtc = now.AddHours(-6),
                CompletedAtUtc = now.AddHours(-4),
                CreatedAtUtc = now.AddHours(-6)
            }
        };

    private static Reservation CompletedReservation(
        Guid listingId,
        Guid ngoId,
        int servings,
        string volunteer,
        string otp,
        ReservationStatus status,
        DateTime claimedAtUtc,
        DateTime completedAtUtc) => new()
    {
        ListingId = listingId,
        NgoId = ngoId,
        ClaimedServings = servings,
        AssignedVolunteerName = volunteer,
        PickupOtpCode = otp,
        Status = status,
        FreshnessVerified = true,
        ClaimedAtUtc = claimedAtUtc,
        CompletedAtUtc = completedAtUtc,
        CreatedAtUtc = claimedAtUtc
    };

    private static IEnumerable<AuditLog> BuildAuditLogs(
        DateTime now,
        User admin,
        User donor1,
        User donor2,
        User ngo1,
        User ngo2,
        User pendingDonor1,
        User pendingDonor2,
        User pendingNgo1,
        User pendingNgo2,
        User rejectedNgo,
        User deactivatedDonor,
        List<FoodListing> listings,
        List<Reservation> reservations)
    {
        static AuditLog Entry(
            Guid? actorId,
            string? actorRole,
            string action,
            string entityType,
            Guid entityId,
            object? details,
            DateTime createdAtUtc) =>
            AuditLogFactory.Create(
                actorUserId: actorId,
                actorRole: actorRole,
                action: action,
                entityType: entityType,
                entityId: entityId,
                details: details,
                ipAddress: "127.0.0.1",
                createdAtUtc: createdAtUtc);

        var donorRole = UserRole.FoodDonor.ToString();
        var ngoRole = UserRole.VerifiedNGO.ToString();
        var adminRole = UserRole.Admin.ToString();
        var userType = nameof(User);
        var listingType = nameof(FoodListing);
        var reservationType = nameof(Reservation);

        return new List<AuditLog>
        {
            Entry(donor1.Id, donorRole, "UserRegistered", userType, donor1.Id,
                new { role = donorRole }, now.AddDays(-10).AddHours(-2)),
            Entry(admin.Id, adminRole, "UserApproved", userType, donor1.Id,
                new { role = donorRole }, now.AddDays(-10)),
            Entry(donor2.Id, donorRole, "UserRegistered", userType, donor2.Id,
                new { role = donorRole }, now.AddDays(-9).AddHours(-2)),
            Entry(admin.Id, adminRole, "UserApproved", userType, donor2.Id,
                new { role = donorRole }, now.AddDays(-9)),
            Entry(ngo1.Id, ngoRole, "UserRegistered", userType, ngo1.Id,
                new { role = ngoRole }, now.AddDays(-8).AddHours(-3)),
            Entry(admin.Id, adminRole, "UserApproved", userType, ngo1.Id,
                new { role = ngoRole }, now.AddDays(-8)),
            Entry(ngo2.Id, ngoRole, "UserRegistered", userType, ngo2.Id,
                new { role = ngoRole }, now.AddDays(-7).AddHours(-2)),
            Entry(admin.Id, adminRole, "UserApproved", userType, ngo2.Id,
                new { role = ngoRole }, now.AddDays(-7)),
            Entry(pendingDonor1.Id, donorRole, "UserRegistered", userType, pendingDonor1.Id,
                new { role = donorRole }, now.AddDays(-2)),
            Entry(pendingDonor2.Id, donorRole, "UserRegistered", userType, pendingDonor2.Id,
                new { role = donorRole }, now.AddDays(-2).AddHours(1)),
            Entry(pendingNgo1.Id, ngoRole, "UserRegistered", userType, pendingNgo1.Id,
                new { role = ngoRole }, now.AddDays(-1)),
            Entry(pendingNgo2.Id, ngoRole, "UserRegistered", userType, pendingNgo2.Id,
                new { role = ngoRole }, now.AddDays(-1).AddHours(1)),
            Entry(rejectedNgo.Id, ngoRole, "UserRegistered", userType, rejectedNgo.Id,
                new { role = ngoRole }, now.AddDays(-5)),
            Entry(admin.Id, adminRole, "UserRejected", userType, rejectedNgo.Id,
                new { reason = RejectedNgoReason }, now.AddDays(-4)),
            Entry(admin.Id, adminRole, "UserDeactivated", userType, deactivatedDonor.Id,
                new { isActive = false }, now.AddDays(-1)),
            Entry(donor1.Id, donorRole, "ListingCreated", listingType, listings[0].Id,
                new { totalServings = listings[0].TotalServings }, now.AddHours(-1)),
            Entry(donor1.Id, donorRole, "ListingCreated", listingType, listings[2].Id,
                new { totalServings = listings[2].TotalServings }, now.AddMinutes(-90)),
            Entry(donor1.Id, donorRole, "ListingCreated", listingType, listings[8].Id,
                new { totalServings = listings[8].TotalServings }, now.AddHours(-9)),
            Entry(ngo1.Id, ngoRole, "ReservationCreated", reservationType, reservations[0].Id,
                new { claimedServings = 80, remainingServings = 120 }, now.AddMinutes(-50)),
            Entry(ngo2.Id, ngoRole, "ReservationCreated", reservationType, reservations[1].Id,
                new { claimedServings = 40, remainingServings = 60 }, now.AddMinutes(-40)),
            Entry(donor2.Id, donorRole, "ReservationPickedUp", reservationType, reservations[3].Id,
                new { claimedServings = 50, freshnessVerified = true }, now.AddHours(-6)),
            Entry(donor1.Id, donorRole, "ReservationPickedUp", reservationType, reservations[4].Id,
                new { claimedServings = 90, freshnessVerified = true }, now.AddHours(-7)),
            Entry(donor2.Id, donorRole, "StaleFoodRejected", reservationType, reservations[6].Id,
                new
                {
                    claimedServings = 40,
                    qualityRemarks = reservations[6].QualityRemarks,
                    hygieneScore = 4.5m
                },
                now.AddHours(-4)),
            Entry(null, null, "ListingExpired", listingType, listings[7].Id,
                new { expiredAtUtc = listings[7].ExpiresAtUtc, cancelledReservations = 0 },
                now.AddHours(-2))
        };
    }

    /// <summary>Builds a tiny but well-formed single-page PDF with a readable title.</summary>
    private static byte[] CreateMinimalPdf(string title)
    {
        using var buffer = new MemoryStream();
        void WriteAscii(string value) => buffer.Write(Encoding.ASCII.GetBytes(value));
        var offsets = new List<long>();

        WriteAscii("%PDF-1.4\n");

        offsets.Add(buffer.Position);
        WriteAscii("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        offsets.Add(buffer.Position);
        WriteAscii("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");

        offsets.Add(buffer.Position);
        WriteAscii("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 360 200] "
                   + "/Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>\nendobj\n");

        var text = $"BT /F1 14 Tf 30 120 Td ({EscapePdfText(title)}) Tj ET";
        offsets.Add(buffer.Position);
        WriteAscii($"4 0 obj\n<< /Length {text.Length} >>\nstream\n{text}\nendstream\nendobj\n");

        offsets.Add(buffer.Position);
        WriteAscii("5 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n");

        var xrefOffset = buffer.Position;
        WriteAscii("xref\n0 6\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            WriteAscii($"{offset:D10} 00000 n \n");
        }

        WriteAscii($"trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");

        return buffer.ToArray();
    }

    private static string EscapePdfText(string value) =>
        value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("(", "\\(", StringComparison.Ordinal)
            .Replace(")", "\\)", StringComparison.Ordinal);
}
