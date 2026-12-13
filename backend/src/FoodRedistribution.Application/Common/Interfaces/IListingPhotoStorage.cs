using FoodRedistribution.Application.Common.Models;

namespace FoodRedistribution.Application.Common.Interfaces;

/// <summary>
/// Private storage for optional surplus-batch photos under <c>App_Data/listing-photos</c>.
/// Implementations validate JPEG/PNG/WebP content and enforce the 5 MB cap.
/// </summary>
public interface IListingPhotoStorage
{
    Task<StoredFileResult> SaveAsync(
        string originalFileName,
        string contentType,
        Stream content,
        CancellationToken cancellationToken = default);

    Task<Stream> OpenReadAsync(
        string storedFileName,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(string storedFileName, CancellationToken cancellationToken = default);

    /// <summary>Returns the MIME type for a stored photo name, derived from its extension.</summary>
    string GetContentType(string storedFileName);
}
