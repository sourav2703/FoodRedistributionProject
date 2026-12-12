namespace FoodRedistribution.Application.Common.Interfaces;

public interface IFileStorageService
{
    /// <summary>
    /// Persists a KYC document outside wwwroot and returns the generated stored file name.
    /// </summary>
    Task<string> SaveAsync(string originalFileName, string contentType, Stream content, CancellationToken cancellationToken = default);

    /// <summary>Opens a stored document for streaming to an authorized admin.</summary>
    Task<Stream> OpenReadAsync(string storedFileName, CancellationToken cancellationToken = default);

    Task DeleteAsync(string storedFileName, CancellationToken cancellationToken = default);
}
