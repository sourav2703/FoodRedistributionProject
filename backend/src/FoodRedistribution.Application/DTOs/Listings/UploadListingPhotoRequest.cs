using Microsoft.AspNetCore.Http;

namespace FoodRedistribution.Application.DTOs.Listings;

/// <summary>Multipart body for <c>POST /api/listings/{id}/photo</c>.</summary>
public sealed class UploadListingPhotoRequest
{
    public IFormFile? File { get; set; }
}
