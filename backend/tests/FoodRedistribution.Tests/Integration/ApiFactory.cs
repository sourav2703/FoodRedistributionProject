using System.Collections.Concurrent;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Infrastructure.Persistence;
using FoodRedistribution.Infrastructure.Storage;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FoodRedistribution.Tests.Integration;

/// <summary>Shared WebApplicationFactory backed by a private in-memory database and temp KYC storage.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@foodrescue.test";
    public const string AdminPassword = "AdminTest123";
    public const string DefaultPassword = "Password123";

    private readonly string _databaseName = $"foodrescue-tests-{Guid.NewGuid():N}";
    private readonly SemaphoreSlim _adminLock = new(1, 1);
    private readonly CapturingEmailService _emailService = new();

    /// <summary>Captures OTP emails instead of sending them so integration tests can verify codes
    /// without the API ever exposing them in an HTTP response.</summary>
    public CapturingEmailService Emails => _emailService;

    public string StorageRoot { get; } =
        Path.Combine(Path.GetTempPath(), "foodrescue-tests", Guid.NewGuid().ToString("N"));

    public Guid? SeededAdminId { get; private set; }

    static ApiFactory()
    {
        // WebApplicationFactory applies IWebHostBuilder configuration after the entry point has
        // already read builder.Configuration, so provide startup-critical values as environment
        // variables that WebApplicationBuilder picks up first.
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Testing");
        Environment.SetEnvironmentVariable(
            "ConnectionStrings__DefaultConnection",
            "Server=(localdb)\\unused;Database=Unused;Trusted_Connection=True");
        Environment.SetEnvironmentVariable(
            "Jwt__Key",
            "integration-test-signing-key-0123456789-abcdef");
        Environment.SetEnvironmentVariable("Jwt__Issuer", "FoodRedistribution.Api");
        Environment.SetEnvironmentVariable("Jwt__Audience", "FoodRedistribution.Client");
        Environment.SetEnvironmentVariable("Jwt__AccessTokenMinutes", "15");
        Environment.SetEnvironmentVariable("Jwt__RefreshTokenDays", "7");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "integration-test-signing-key-0123456789-abcdef",
                ["Jwt:Issuer"] = "FoodRedistribution.Api",
                ["Jwt:Audience"] = "FoodRedistribution.Client",
                ["Jwt:AccessTokenMinutes"] = "15",
                ["Jwt:RefreshTokenDays"] = "7",
                ["ConnectionStrings:DefaultConnection"] =
                    "Server=(localdb)\\unused;Database=Unused;Trusted_Connection=True"
            });
        });

        builder.ConfigureServices(services =>
        {
            // Replace the SQL Server registration with the in-memory provider.
            foreach (var descriptor in services
                         .Where(d => d.ServiceType.FullName?.Contains("DbContextOptions") == true)
                         .ToList())
            {
                services.Remove(descriptor);
            }

            services.RemoveAll<AppDbContext>();
            services.RemoveAll<IFileStorageService>();
            services.RemoveAll<IEmailService>();

            services.AddDbContext<AppDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));

            services.AddSingleton<IFileStorageService>(
                new LocalFileStorageService(StorageRoot));

            services.AddSingleton<IEmailService>(_emailService);
        });
    }

    public async Task<Guid> EnsureAdminAsync()
    {
        if (SeededAdminId.HasValue)
        {
            return SeededAdminId.Value;
        }

        await _adminLock.WaitAsync();
        try
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

            var admin = await db.Users.SingleOrDefaultAsync(u => u.Email == AdminEmail);
            if (admin is null)
            {
                admin = new User
                {
                    FullName = "Test Administrator",
                    Email = AdminEmail,
                    PasswordHash = passwordHasher.Hash(AdminPassword),
                    PhoneNumber = "9000000000",
                    Role = UserRole.Admin,
                    VerificationStatus = VerificationStatus.Approved,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                };

                db.Users.Add(admin);
                await db.SaveChangesAsync();
            }

            SeededAdminId = admin.Id;
            return admin.Id;
        }
        finally
        {
            _adminLock.Release();
        }
    }

    public async Task<User> CreateUserAsync(
        UserRole role,
        VerificationStatus verificationStatus,
        string? email = null,
        bool isActive = true,
        string password = DefaultPassword,
        int? maxServingCapacity = null,
        double? latitude = null,
        double? longitude = null)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        var user = new User
        {
            FullName = $"{role} Test User",
            Email = email ?? $"{role.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}@example.test",
            PasswordHash = passwordHasher.Hash(password),
            PhoneNumber = "9000000000",
            Role = role,
            VerificationStatus = verificationStatus,
            IsActive = isActive,
            CreatedAtUtc = DateTime.UtcNow,
            FssaiLicenseNumber = role == UserRole.FoodDonor ? "FSSAI-TEST-1" : null,
            NgoRegistrationNumber = role == UserRole.VerifiedNGO ? "NGO-TEST-1" : null,
            DistributingAgencyName = role == UserRole.VerifiedNGO ? "Test Agency" : null,
            MaxServingCapacity = role == UserRole.VerifiedNGO ? maxServingCapacity ?? 100 : null,
            Latitude = latitude,
            Longitude = longitude
        };

        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public async Task<T> QueryDbAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await query(db);
    }

    public async Task ExecuteDbAsync(Func<AppDbContext, Task> action)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await action(db);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            _adminLock.Dispose();

            try
            {
                if (Directory.Exists(StorageRoot))
                {
                    Directory.Delete(StorageRoot, recursive: true);
                }
            }
            catch
            {
                // Test cleanup is best-effort.
            }
        }
    }
}

[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api-integration";
}

/// <summary>Test double that records the latest OTP per address instead of using SMTP.</summary>
public sealed class CapturingEmailService : IEmailService
{
    private readonly ConcurrentDictionary<string, string> _codes =
        new(StringComparer.OrdinalIgnoreCase);

    public Task SendOtpEmailAsync(
        string toEmail,
        string subject,
        string otpCode,
        string purpose,
        CancellationToken cancellationToken = default)
    {
        _codes[toEmail] = otpCode;
        return Task.CompletedTask;
    }

    public string? OtpFor(string email) =>
        _codes.TryGetValue(email, out var code) ? code : null;
}
