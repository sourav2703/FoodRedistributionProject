using FoodRedistribution.Application.Common.Models;

namespace FoodRedistribution.Application.Common.Interfaces;

public interface IFileStorageService
{
    /// <summary>
    /// Validates and persists a KYC document outside wwwroot. Returns the generated stored file
    /// name plus integrity metadata.
    /// </summary>
    Task<StoredFileResult> SaveAsync(string originalFileName, string contentType, Stream content, CancellationToken cancellationToken = default);

    /// <summary>Opens a stored document for streaming to an authorized admin.</summary>
    Task<Stream> OpenReadAsync(string storedFileName, CancellationToken cancellationToken = default);

    Task DeleteAsync(string storedFileName, CancellationToken cancellationToken = default);
}
