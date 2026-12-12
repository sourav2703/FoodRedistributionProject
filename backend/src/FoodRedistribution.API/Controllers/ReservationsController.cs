using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Listings;
using FoodRedistribution.Application.DTOs.Reservations;
using FoodRedistribution.Application.Features.Reservations;
using FoodRedistribution.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FoodRedistribution.API.Controllers;

[ApiController]
[Route("api/reservations")]
[Authorize]
[Produces("application/json")]
public class ReservationsController : ControllerBase
{
    private readonly ReservationService _reservationService;
    private readonly ICurrentUserService _currentUser;

    public ReservationsController(
        ReservationService reservationService,
        ICurrentUserService currentUser)
    {
        _reservationService = reservationService;
        _currentUser = currentUser;
    }

    /// <summary>Atomically claims servings from a listing (approved, active NGO only).</summary>
    [HttpPost("/api/listings/{listingId:guid}/claim")]
    [Authorize(Roles = "VerifiedNGO")]
    [ProducesResponseType(typeof(NgoReservationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<NgoReservationDto>> Claim(
        Guid listingId,
        [FromBody] ClaimListingRequest request,
        CancellationToken cancellationToken)
    {
        var reservation = await _reservationService.ClaimAsync(
            listingId,
            CurrentUserId(),
            request,
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(reservation);
    }

    /// <summary>Verifies the pickup OTP and freshness at handover (owning donor only).</summary>
    [HttpPost("{reservationId:guid}/verify-handover")]
    [Authorize(Roles = "FoodDonor")]
    [ProducesResponseType(typeof(DonorReservationDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DonorReservationDto>> VerifyHandover(
        Guid reservationId,
        [FromBody] VerifyHandoverRequest request,
        CancellationToken cancellationToken)
    {
        var reservation = await _reservationService.VerifyHandoverAsync(
            reservationId,
            CurrentUserId(),
            request,
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(reservation);
    }

    /// <summary>Cancels an active claim, restoring servings when the listing has not expired.</summary>
    [HttpPost("{reservationId:guid}/cancel")]
    [Authorize(Roles = "VerifiedNGO")]
    [ProducesResponseType(typeof(NgoReservationDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<NgoReservationDto>> Cancel(
        Guid reservationId,
        CancellationToken cancellationToken)
    {
        var reservation = await _reservationService.CancelAsync(
            reservationId,
            CurrentUserId(),
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(reservation);
    }

    /// <summary>The NGO's claims, including the pickup OTP and donor/pickup details.</summary>
    [HttpGet("mine")]
    [Authorize(Roles = "VerifiedNGO")]
    [ProducesResponseType(typeof(IReadOnlyList<NgoReservationDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<NgoReservationDto>>> GetMine(
        CancellationToken cancellationToken)
    {
        var reservations = await _reservationService.GetMineAsync(
            CurrentUserId(),
            cancellationToken);

        return Ok(reservations);
    }

    /// <summary>Single pickup for the dedicated /pickups/:id page (owner NGO or Admin).</summary>
    [HttpGet("{reservationId:guid}")]
    [ProducesResponseType(typeof(NgoReservationDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<NgoReservationDto>> GetById(
        Guid reservationId,
        CancellationToken cancellationToken)
    {
        var reservation = await _reservationService.GetByIdAsync(
            reservationId,
            CurrentUserId(),
            _currentUser.Role == "Admin",
            cancellationToken);

        return Ok(reservation);
    }

    private Guid CurrentUserId() =>
        _currentUser.UserId
        ?? throw new UnauthorizedException("The access token does not contain a valid user identifier.")
        {
            Code = "INVALID_TOKEN"
        };
}
