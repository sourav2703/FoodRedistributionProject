using FoodRedistribution.Application.Common.Auditing;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace FoodRedistribution.Infrastructure.Identity;

/// <summary>
/// Idempotently ensures a ready-to-use admin account exists in Development so the
/// Swagger Admin endpoints can be exercised without a separate provisioning step.
/// The demo password comes from configuration (<c>Seed:DemoPassword</c>) and is never
/// hard-coded in source.
/// </summary>
public class DefaultAdminSeeder
{
    public const string Email = "admin@foodrescue.local";
    public const string FullName = "Portal Administrator";
    public const string PhoneNumber = "+910000000000";

    private readonly AppDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IDateTimeProvider _clock;
    private readonly IConfiguration _configuration;

    public DefaultAdminSeeder(
        AppDbContext db,
        IPasswordHasher passwordHasher,
        IDateTimeProvider clock,
        IConfiguration configuration)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _clock = clock;
        _configuration = configuration;
    }

    /// <returns><c>true</c> when the account was created; <c>false</c> when it already existed.</returns>
    public async Task<bool> SeedAsync(CancellationToken cancellationToken = default)
    {
        var exists = await _db.Users.AnyAsync(
            u => u.Email == Email,
            cancellationToken);

        if (exists)
        {
            return false;
        }

        var demoPassword = _configuration["Seed:DemoPassword"];
        if (string.IsNullOrWhiteSpace(demoPassword))
        {
            throw new InvalidOperationException(
                "Seed:DemoPassword must be configured before the default admin can be seeded.");
        }

        var now = _clock.UtcNow;
        var admin = new User
        {
            FullName = FullName,
            Email = Email,
            PasswordHash = _passwordHasher.Hash(demoPassword),
            PhoneNumber = PhoneNumber,
            Role = UserRole.Admin,
            VerificationStatus = VerificationStatus.Approved,
            IsActive = true,
            HygieneScore = 100m,
            CreatedAtUtc = now
        };

        _db.Users.Add(admin);
        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: admin.Id,
            actorRole: UserRole.Admin.ToString(),
            action: "DefaultAdminSeeded",
            entityType: nameof(User),
            entityId: admin.Id,
            details: new { email = Email },
            ipAddress: null,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
