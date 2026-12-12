namespace FoodRedistribution.Application.Common.Models;

/// <summary>
/// Metadata produced when a KYC document is persisted by <c>IFileStorageService</c>.
/// </summary>
public sealed record StoredFileResult(
    string StoredFileName,
    string ContentType,
    long FileSizeBytes,
    string Sha256Hash);
