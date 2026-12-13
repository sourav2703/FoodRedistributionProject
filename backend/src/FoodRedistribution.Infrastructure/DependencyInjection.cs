using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Infrastructure.Identity;
using FoodRedistribution.Infrastructure.Persistence;
using FoodRedistribution.Infrastructure.Services;
using FoodRedistribution.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace FoodRedistribution.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Connection string 'DefaultConnection' is not configured.");

        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
                sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)));

        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddSingleton<IDateTimeProvider, SystemClock>();

        services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
        services.AddSingleton<IOtpGenerator, CryptoOtpGenerator>();
        services.AddScoped<IEmailService, SmtpEmailService>();
        services.AddScoped<ITokenService, JwtTokenService>();
        services.AddScoped<DbInitializer>();

        services.AddSingleton<IFileStorageService>(sp =>
        {
            var environment = sp.GetRequiredService<IHostEnvironment>();
            return new LocalFileStorageService(
                Path.Combine(environment.ContentRootPath, "App_Data", "kyc-documents"));
        });

        services.AddSingleton<IListingPhotoStorage>(sp =>
        {
            var environment = sp.GetRequiredService<IHostEnvironment>();
            return new LocalListingPhotoStorage(
                Path.Combine(environment.ContentRootPath, "App_Data", "listing-photos"));
        });

        services.AddSingleton<IPickupProofStorage>(sp =>
        {
            var environment = sp.GetRequiredService<IHostEnvironment>();
            return new LocalPickupProofStorage(
                Path.Combine(environment.ContentRootPath, "wwwroot", "uploads", "proofs"));
        });

        return services;
    }
}
