using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Claims;
using FoodRedistribution.Application.DTOs.Reservations;
using FoodRedistribution.Application.Features.Claims;
using FoodRedistribution.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FoodRedistribution.API.Controllers;

[ApiController]
[Route("api/claims")]
[Authorize]
[Produces("application/json")]
public class ClaimsController : ControllerBase
{
    private readonly ClaimTrackingService _claimTrackingService;
    private readonly ICurrentUserService _currentUser;

    public ClaimsController(
        ClaimTrackingService claimTrackingService,
        ICurrentUserService currentUser)
    {
        _claimTrackingService = claimTrackingService;
        _currentUser = currentUser;
    }

    /// <summary>Assigns or updates the volunteer delivering an active claim (owning NGO).</summary>
    [HttpPut("{claimId:guid}/volunteer")]
    [Authorize(Roles = "VerifiedNGO")]
    [ProducesResponseType(typeof(NgoReservationDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<NgoReservationDto>> AssignVolunteer(
        Guid claimId,
        [FromBody] AssignVolunteerRequest request,
        CancellationToken cancellationToken)
    {
        var claim = await _claimTrackingService.AssignVolunteerAsync(
            claimId,
            CurrentUserId(),
            request,
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(claim);
    }

    /// <summary>Marks the volunteer as en route and broadcasts the timeline update.</summary>
    [HttpPut("{claimId:guid}/on-the-way")]
    [Authorize(Roles = "VerifiedNGO")]
    [ProducesResponseType(typeof(NgoReservationDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<NgoReservationDto>> MarkOnTheWay(
        Guid claimId,
        CancellationToken cancellationToken)
    {
        var claim = await _claimTrackingService.MarkOnTheWayAsync(
            claimId,
            CurrentUserId(),
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(claim);
    }

    /// <summary>Uploads/replaces the pickup-proof photo (JPG/PNG/WebP, max 5 MB).</summary>
    [HttpPost("{claimId:guid}/pickup-proof")]
    [Authorize(Roles = "VerifiedNGO")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType(typeof(NgoReservationDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<NgoReservationDto>> UploadPickupProof(
        Guid claimId,
        [FromForm] UploadPickupProofRequest request,
        CancellationToken cancellationToken)
    {
        var file = request.File;

        if (file is null || file.Length <= 0)
        {
            throw new DomainException("Choose a pickup-proof photo to upload.")
            {
                Code = "PICKUP_PROOF_EMPTY"
            };
        }

        await using var stream = file.OpenReadStream();
        var claim = await _claimTrackingService.UploadPickupProofAsync(
            claimId,
            CurrentUserId(),
            file.FileName,
            file.ContentType,
            stream,
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(claim);
    }

    /// <summary>Chronological donor↔NGO chat history for a claim.</summary>
    [HttpGet("{claimId:guid}/messages")]
    [Authorize(Roles = "FoodDonor,VerifiedNGO")]
    [ProducesResponseType(typeof(IReadOnlyList<ClaimMessageDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ClaimMessageDto>>> GetMessages(
        Guid claimId,
        CancellationToken cancellationToken)
    {
        var messages = await _claimTrackingService.GetMessagesAsync(
            claimId,
            CurrentUserId(),
            cancellationToken);

        return Ok(messages);
    }

    /// <summary>Submits one 1–5 star rating after pickup (donor or NGO participant).</summary>
    [HttpPost("{claimId:guid}/ratings")]
    [Authorize(Roles = "FoodDonor,VerifiedNGO")]
    [ProducesResponseType(typeof(ClaimRatingDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<ClaimRatingDto>> SubmitRating(
        Guid claimId,
        [FromBody] SubmitClaimRatingRequest request,
        CancellationToken cancellationToken)
    {
        var rating = await _claimTrackingService.SubmitRatingAsync(
            claimId,
            CurrentUserId(),
            request,
            cancellationToken);

        return StatusCode(StatusCodes.Status201Created, rating);
    }

    /// <summary>Public average rating, rating count and top trust tags for a user.</summary>
    [HttpGet("/api/users/{userId:guid}/rating-summary")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(UserRatingSummaryDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserRatingSummaryDto>> GetRatingSummary(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var summary = await _claimTrackingService.GetRatingSummaryAsync(
            userId,
            cancellationToken);

        return Ok(summary);
    }

    private Guid CurrentUserId() =>
        _currentUser.UserId
        ?? throw new UnauthorizedException("The access token does not contain a valid user identifier.")
        {
            Code = "INVALID_TOKEN"
        };
}
