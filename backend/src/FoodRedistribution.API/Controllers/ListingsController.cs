using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Listings;
using FoodRedistribution.Application.Features.Listings;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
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

    /// <summary>Anonymous environmental-impact counters for the Public Home page.</summary>
    [HttpGet("public/impact")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PublicImpactDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PublicImpactDto>> GetPublicImpact(
        CancellationToken cancellationToken)
    {
        var impact = await _listingService.GetPublicImpactAsync(cancellationToken);
        return Ok(impact);
    }

    /// <summary>Streams an optional listing photo; 404 when the batch has no photo.</summary>
    [HttpGet("{id:guid}/photo")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPhoto(Guid id, CancellationToken cancellationToken)
    {
        var photo = await _listingService.GetPhotoAsync(id, cancellationToken);

        if (photo is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public,max-age=3600";
        return File(photo.Value.Content, photo.Value.ContentType);
    }

    /// <summary>Uploads or replaces the owning donor's food photo (JPG/PNG/WebP, max 5 MB).</summary>
    [HttpPost("{id:guid}/photo")]
    [Authorize(Roles = "FoodDonor")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType(typeof(DonorListingDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DonorListingDto>> UploadPhoto(
        Guid id,
        [FromForm] UploadListingPhotoRequest request,
        CancellationToken cancellationToken)
    {
        var file = request.File;

        if (file is null || file.Length <= 0)
        {
            throw new DomainException("Choose a food photo to upload.")
            {
                Code = "LISTING_PHOTO_EMPTY"
            };
        }

        await using var stream = file.OpenReadStream();
        var listing = await _listingService.UploadPhotoAsync(
            CurrentUserId(),
            id,
            file.FileName,
            file.ContentType,
            stream,
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(listing);
    }

    /// <summary>Edits a completely unclaimed batch owned by the caller.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = "FoodDonor")]
    [ProducesResponseType(typeof(DonorListingDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DonorListingDto>> Update(
        Guid id,
        [FromBody] UpdateListingRequest request,
        CancellationToken cancellationToken)
    {
        var listing = await _listingService.UpdateUnclaimedAsync(
            CurrentUserId(),
            id,
            request,
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(listing);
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
