namespace FoodRedistribution.Application.Common.Interfaces;

/// <summary>
/// Stores pickup-proof photos in the public <c>wwwroot/uploads/proofs</c> folder and returns
/// the relative URL saved on the claim. JPEG/PNG/WebP only, max 5 MB.
/// </summary>
public interface IPickupProofStorage
{
    Task<string> SaveAsync(
        string originalFileName,
        string contentType,
        Stream content,
        CancellationToken cancellationToken = default);
}
