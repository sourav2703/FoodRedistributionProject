using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Listings;
using FoodRedistribution.Application.Features.Listings;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FoodRedistribution.API.Controllers;

[ApiController]
[Route("api/listings")]
[Authorize]
[Produces("application/json")]
public class ListingsController : ControllerBase
{
    private readonly ListingService _listingService;
    private readonly ICurrentUserService _currentUser;

    public ListingsController(ListingService listingService, ICurrentUserService currentUser)
    {
        _listingService = listingService;
        _currentUser = currentUser;
    }

    /// <summary>Creates a surplus food listing (approved, active FoodDonor only).</summary>
    [HttpPost]
    [Authorize(Roles = "FoodDonor")]
    [ProducesResponseType(typeof(DonorListingDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<DonorListingDto>> Create(
        [FromBody] CreateListingRequest request,
        CancellationToken cancellationToken)
    {
        var listing = await _listingService.CreateAsync(
            CurrentUserId(),
            request,
            _currentUser.IpAddress,
            cancellationToken);

        return Created($"/api/listings/{listing.Id}", listing);
    }

    /// <summary>
    /// Public Pan-India explorer feed. No login required; returns active batches without donor
    /// phone/email or reservation OTPs, with optional distance from a lat/lng origin.
    /// </summary>
    [HttpGet("public")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<PublicListingDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PublicListingDto>>> GetPublic(
        [FromQuery] double? lat,
        [FromQuery] double? lng,
        [FromQuery] FoodCategory? category,
        [FromQuery] string? search,
        [FromQuery] string? sortBy,
        CancellationToken cancellationToken)
    {
        var listings = await _listingService.GetPublicAsync(
            lat,
            lng,
            category,
            search,
            sortBy,
            cancellationToken);

        return Ok(listings);
    }

    /// <summary>Live feed of claimable listings with Haversine distance from the NGO.</summary>
    [HttpGet("live")]
    [Authorize(Roles = "VerifiedNGO")]
    [ProducesResponseType(typeof(IReadOnlyList<ListingFeedItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ListingFeedItemDto>>> GetLive(
        [FromQuery] double? lat,
        [FromQuery] double? lng,
        [FromQuery] FoodCategory? category,
        [FromQuery] string? sortBy,
        CancellationToken cancellationToken)
    {
        var listings = await _listingService.GetLiveAsync(
            CurrentUserId(),
            lat,
            lng,
            category,
            sortBy,
            cancellationToken);

        return Ok(listings);
    }

    /// <summary>The donor's own listings with nested, OTP-free reservation summaries.</summary>
    [HttpGet("mine")]
    [Authorize(Roles = "FoodDonor")]
    [ProducesResponseType(typeof(IReadOnlyList<DonorListingDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DonorListingDto>>> GetMine(
        CancellationToken cancellationToken)
    {
        var listings = await _listingService.GetMineAsync(CurrentUserId(), cancellationToken);
        return Ok(listings);
    }

    /// <summary>Full listing details for the dedicated /listings/:id page (all roles).</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ListingDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ListingDetailDto>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var listing = await _listingService.GetByIdAsync(id, cancellationToken);
        return Ok(listing);
    }

    /// <summary>Cancels a completely unclaimed batch and removes it from NGO feeds.</summary>
    [HttpPost("{id:guid}/cancel")]
    [Authorize(Roles = "FoodDonor")]
    [ProducesResponseType(typeof(DonorListingDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DonorListingDto>> Cancel(
        Guid id,
        CancellationToken cancellationToken)
    {
        var listing = await _listingService.CancelUnclaimedAsync(
            CurrentUserId(),
            id,
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(listing);
    }

    private Guid CurrentUserId() =>
        _currentUser.UserId
        ?? throw new UnauthorizedException("The access token does not contain a valid user identifier.")
        {
            Code = "INVALID_TOKEN"
        };
}
