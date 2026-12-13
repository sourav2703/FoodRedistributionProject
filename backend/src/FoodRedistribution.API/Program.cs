using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FluentValidation.AspNetCore;
using FoodRedistribution.API.Authorization;
using FoodRedistribution.API.Hubs;
using FoodRedistribution.API.Middleware;
using FoodRedistribution.API.Realtime;
using FoodRedistribution.API.Serialization;
using FoodRedistribution.API.Services;
using FoodRedistribution.Application;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Infrastructure;
using FoodRedistribution.Infrastructure.BackgroundJobs;
using FoodRedistribution.Infrastructure.Identity;
using FoodRedistribution.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using Serilog.Events;

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("logs/log-.txt", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14)
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog();

    // Create the public proof folder before the host resolves WebRootPath, so UseStaticFiles
    // always serves wwwroot/uploads/proofs even on a fresh deployment or machine.
    Directory.CreateDirectory(
        Path.Combine(
            builder.Environment.ContentRootPath,
            "wwwroot",
            "uploads",
            "proofs"));

    builder.Services.AddApplication();
    builder.Services.AddMemoryCache();
    builder.Services.AddInfrastructure(builder.Configuration);

    builder.Services
        .AddControllers()
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
            // DB timestamps arrive as DateTimeKind.Unspecified; force a trailing Z so the
            // Angular client never shifts them by the browser's UTC offset.
            options.JsonSerializerOptions.Converters.Add(new UtcDateTimeJsonConverter());
        });

    builder.Services.AddFluentValidationAutoValidation();

    // Protects the free Gmail SMTP quota: at most three OTP requests per IP in five minutes.
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

        // Integration tests exercise registration/login OTP flows from one loopback address,
        // so the Testing host gets a high ceiling while Development/Production keep 3 per 5 min.
        var otpPermitLimit = builder.Environment.IsEnvironment("Testing") ? 1_000 : 3;

        options.AddPolicy("otp-policy", httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = otpPermitLimit,
                    Window = TimeSpan.FromMinutes(5),
                    QueueLimit = 0,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                }));

        options.OnRejected = async (context, cancellationToken) =>
        {
            context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.HttpContext.Response.ContentType = "application/json";

            await context.HttpContext.Response.WriteAsync(
                JsonSerializer.Serialize(new
                {
                    status = StatusCodes.Status429TooManyRequests,
                    title = "Too many OTP requests",
                    detail = "Please wait a few minutes before requesting another one-time code.",
                    code = "OTP_RATE_LIMITED"
                }),
                cancellationToken);
        };
    });

    builder.Services.AddSignalR()
        .AddJsonProtocol(options =>
        {
            // Enums travel as strings on SignalR payloads, matching the REST contract.
            options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
            options.PayloadSerializerOptions.Converters.Add(new UtcDateTimeJsonConverter());
        });

    builder.Services.AddScoped<IRealTimeNotifier, SignalRRealTimeNotifier>();
    builder.Services.AddSingleton<ExcelExportService>();

    // The expiry worker is disabled under the integration test host, where it would race
    // with tests that deliberately create overdue rows.
    if (!builder.Environment.IsEnvironment("Testing"))
    {
        builder.Services.AddHostedService<ListingExpiryBackgroundService>();
    }

    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "Food Redistribution API",
            Version = "v1",
            Description = "Real-time surplus food redistribution portal — authentication, KYC and admin governance."
        });

        options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "Paste the raw JWT access token (without the 'Bearer ' prefix)."
        });

        options.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference
                    {
                        Type = ReferenceType.SecurityScheme,
                        Id = "Bearer"
                    }
                },
                Array.Empty<string>()
            }
        });
    });

    // Local development plus any explicitly configured deployment origins (Cors:AllowedOrigins)
    // and Vercel preview/production domains. SetIsOriginAllowed keeps AllowCredentials valid for
    // SignalR, which AllowAnyOrigin would not.
    var allowedOrigins = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "http://localhost:4200"
    };

    foreach (var origin in builder.Configuration
                 .GetSection("Cors:AllowedOrigins")
                 .GetChildren()
                 .Select(child => child.Value)
                 .Where(value => !string.IsNullOrWhiteSpace(value)))
    {
        allowedOrigins.Add(origin!.Trim().TrimEnd('/'));
    }

    builder.Services.AddCors(options =>
    {
        options.AddPolicy("AngularClient", policy => policy
            .SetIsOriginAllowed(origin =>
            {
                if (string.IsNullOrWhiteSpace(origin))
                {
                    return false;
                }

                if (allowedOrigins.Contains(origin.TrimEnd('/')))
                {
                    return true;
                }

                return Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                       && uri.Scheme == Uri.UriSchemeHttps
                       && (uri.Host.Equals("vercel.app", StringComparison.OrdinalIgnoreCase)
                           || uri.Host.EndsWith(".vercel.app", StringComparison.OrdinalIgnoreCase));
            })
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials());
    });

    var jwtKey = builder.Configuration["Jwt:Key"]
        ?? throw new InvalidOperationException("Jwt:Key is not configured.");
    var jwtIssuer = builder.Configuration["Jwt:Issuer"]
        ?? throw new InvalidOperationException("Jwt:Issuer is not configured.");
    var jwtAudience = builder.Configuration["Jwt:Audience"]
        ?? throw new InvalidOperationException("Jwt:Audience is not configured.");

    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtIssuer,
                ValidateAudience = true,
                ValidAudience = jwtAudience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = "name",
                RoleClaimType = "role"
            };

            // WebSocket clients cannot send Authorization headers, so SignalR negotiates the
            // access token via the query string.
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var accessToken = context.Request.Query["access_token"];

                    if (!string.IsNullOrEmpty(accessToken)
                        && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                    {
                        context.Token = accessToken;
                    }

                    return Task.CompletedTask;
                }
            };
        });

    builder.Services.AddAuthorization(options =>
    {
        options.AddPolicy("VerifiedActiveUser", policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.AddRequirements(new ActiveAccountRequirement());
        });
    });
    builder.Services.AddScoped<IAuthorizationHandler, ActiveAccountAuthorizationHandler>();

    var app = builder.Build();

    // Apply migrations and provision the default Admin on every real host (Development,
    // Production and Staging). The Testing host uses EF InMemory and keeps its own setup.
    if (!app.Environment.IsEnvironment("Testing"))
    {
        using var scope = app.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<DbInitializer>().SeedAsync();
    }

    app.UseMiddleware<GlobalExceptionHandlingMiddleware>();

    app.UseSerilogRequestLogging();

    // Serves pickup-proof photos from wwwroot/uploads/proofs in every environment.
    app.UseStaticFiles();

    // Swagger is a development aid; the integration tests run under the "Testing" environment.
    if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
    {
        app.UseSwagger();
        app.UseSwaggerUI();
        // Intentionally no UseHttpsRedirection() in Development: the Angular dev proxy
        // would receive a 307 redirect and CORS would fail.
    }

    app.UseCors("AngularClient");
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseMiddleware<ActiveAccountMiddleware>();
    app.UseAuthorization();

    app.MapControllers();
    app.MapHub<FoodDispatchHub>("/hubs/food-rescue");

    app.MapGet("/api/health", () => Results.Ok(new
    {
        status = "Healthy",
        utcNow = DateTime.UtcNow
    }));

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Host terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program
{
}
