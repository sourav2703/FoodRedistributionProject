namespace FoodRedistribution.Application.Common.Interfaces;

/// <summary>
/// SignalR publishing abstraction. Implementations must be called only after SaveChanges succeeds.
/// </summary>
public interface IRealTimeNotifier
{
    Task NotifyNewListingAvailable(object payload, CancellationToken cancellationToken = default);
    Task NotifyListingUpdated(object payload, CancellationToken cancellationToken = default);
    Task NotifyListingExpired(object payload, CancellationToken cancellationToken = default);
    Task NotifyQualityAlertLogged(object payload, CancellationToken cancellationToken = default);
}
