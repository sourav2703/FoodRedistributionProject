using FluentValidation;
using FoodRedistribution.Application.Features.Admin;
using FoodRedistribution.Application.Features.Auth;
using FoodRedistribution.Application.Features.Claims;
using FoodRedistribution.Application.Features.Listings;
using FoodRedistribution.Application.Features.Reservations;
using Microsoft.Extensions.DependencyInjection;

namespace FoodRedistribution.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);

        services.AddScoped<AuthService>();
        services.AddSingleton<AuthOtpStore>();
        services.AddScoped<AdminAccountService>();
        services.AddScoped<AdminAnalyticsService>();
        services.AddScoped<AdminListingService>();
        services.AddScoped<ListingService>();
        services.AddScoped<ReservationService>();
        services.AddScoped<ClaimTrackingService>();
        services.AddScoped<ListingExpirySweeper>();

        return services;
    }
}
