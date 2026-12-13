using FoodRedistribution.Application.DTOs.Claims;
using FoodRedistribution.Application.DTOs.Realtime;

namespace FoodRedistribution.Application.Common.Interfaces;

/// <summary>
/// SignalR publishing abstraction. Implementations must be called only after the database
/// transaction has committed successfully.
/// </summary>
public interface IRealTimeNotifier
{
    Task NotifyNewListingAvailable(
        NewListingAvailableEvent payload,
        CancellationToken cancellationToken = default);

    Task NotifyListingUpdated(
        ListingUpdatedEvent payload,
        Guid donorId,
        CancellationToken cancellationToken = default);

    Task NotifyListingExpired(
        ListingExpiredEvent payload,
        Guid donorId,
        CancellationToken cancellationToken = default);

    Task NotifyQualityAlertLogged(
        QualityAlertLoggedEvent payload,
        CancellationToken cancellationToken = default);

    Task NotifyClaimStatusUpdated(
        ClaimStatusUpdatedEvent payload,
        Guid claimId,
        CancellationToken cancellationToken = default);
}
