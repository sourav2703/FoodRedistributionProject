using FoodRedistribution.Application.Features.Listings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FoodRedistribution.Infrastructure.BackgroundJobs;

/// <summary>
/// Sweeps overdue surplus listings every 30 seconds, aligned to UTC boundaries. The sweep
/// itself lives in <see cref="ListingExpirySweeper"/> so it can be unit-tested without a host.
/// </summary>
public class ListingExpiryBackgroundService : BackgroundService
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(30);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ListingExpiryBackgroundService> _logger;

    public ListingExpiryBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<ListingExpiryBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var expired = await SweepExpiredListingsAsync(stoppingToken);
                if (expired > 0)
                {
                    _logger.LogInformation(
                        "Expired {Count} surplus listing(s) during the background sweep.",
                        expired);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // A failed sweep must never crash the host.
                _logger.LogError(ex, "The surplus listing expiry sweep failed.");
            }

            try
            {
                await Task.Delay(ComputeDelayUntilNextTick(DateTime.UtcNow), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>Runs one sweep in its own DI scope. Also used directly by tests.</summary>
    public async Task<int> SweepExpiredListingsAsync(CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<ListingExpirySweeper>();
        return await sweeper.SweepAsync(cancellationToken);
    }

    /// <summary>Delays until the next :00 or :30 UTC boundary.</summary>
    internal static TimeSpan ComputeDelayUntilNextTick(DateTime utcNow)
    {
        var secondsIntoHalfMinute = utcNow.Second % 30;
        var secondsToWait = SweepInterval.TotalSeconds - secondsIntoHalfMinute;
        return TimeSpan.FromSeconds(secondsToWait);
    }
}
