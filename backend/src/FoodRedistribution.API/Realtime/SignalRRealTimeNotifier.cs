using FoodRedistribution.API.Hubs;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Claims;
using FoodRedistribution.Application.DTOs.Realtime;
using Microsoft.AspNetCore.SignalR;

namespace FoodRedistribution.API.Realtime;

/// <summary>
/// Dispatches post-commit SignalR events. Callers are responsible for invoking these methods
/// only after <c>SaveChangesAsync</c> (and the transaction commit) has succeeded.
/// </summary>
public sealed class SignalRRealTimeNotifier : IRealTimeNotifier
{
    private readonly IHubContext<FoodDispatchHub> _hub;

    public SignalRRealTimeNotifier(IHubContext<FoodDispatchHub> hub)
    {
        _hub = hub;
    }

    public Task NotifyNewListingAvailable(
        NewListingAvailableEvent payload,
        CancellationToken cancellationToken = default) =>
        _hub.Clients
            .Group(FoodDispatchHub.VerifiedNgosGroup)
            .SendAsync("NewListingAvailable", payload, cancellationToken);

    public Task NotifyListingUpdated(
        ListingUpdatedEvent payload,
        Guid donorId,
        CancellationToken cancellationToken = default) =>
        Task.WhenAll(
            _hub.Clients
                .Group(FoodDispatchHub.VerifiedNgosGroup)
                .SendAsync("ListingUpdated", payload, cancellationToken),
            _hub.Clients
                .Group(FoodDispatchHub.DonorGroup(donorId))
                .SendAsync("ListingUpdated", payload, cancellationToken));

    public Task NotifyListingExpired(
        ListingExpiredEvent payload,
        Guid donorId,
        CancellationToken cancellationToken = default) =>
        Task.WhenAll(
            _hub.Clients
                .Group(FoodDispatchHub.VerifiedNgosGroup)
                .SendAsync("ListingExpired", payload, cancellationToken),
            _hub.Clients
                .Group(FoodDispatchHub.DonorGroup(donorId))
                .SendAsync("ListingExpired", payload, cancellationToken));

    public Task NotifyQualityAlertLogged(
        QualityAlertLoggedEvent payload,
        CancellationToken cancellationToken = default) =>
        Task.WhenAll(
            _hub.Clients
                .Group(FoodDispatchHub.AdminsGroup)
                .SendAsync("QualityAlertLogged", payload, cancellationToken),
            _hub.Clients
                .Group(FoodDispatchHub.DonorGroup(payload.DonorId))
                .SendAsync("QualityAlertLogged", payload, cancellationToken),
            _hub.Clients
                .Group(FoodDispatchHub.VerifiedNgosGroup)
                .SendAsync("QualityAlertLogged", payload, cancellationToken));

    public Task NotifyClaimStatusUpdated(
        ClaimStatusUpdatedEvent payload,
        Guid claimId,
        CancellationToken cancellationToken = default) =>
        _hub.Clients
            .Group(FoodDispatchHub.ClaimGroup(claimId))
            .SendAsync("ClaimStatusUpdated", payload, cancellationToken);
}
