using FluentValidation;
using FoodRedistribution.Application.Features.Admin;
using FoodRedistribution.Application.Features.Auth;
using Microsoft.Extensions.DependencyInjection;

namespace FoodRedistribution.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);

        services.AddScoped<AuthService>();
        services.AddScoped<AdminAccountService>();

        return services;
    }
}
