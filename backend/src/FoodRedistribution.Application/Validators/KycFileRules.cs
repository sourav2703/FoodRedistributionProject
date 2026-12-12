using Microsoft.AspNetCore.Http;

namespace FoodRedistribution.Application.Validators;

/// <summary>
/// Shared KYC file rules used by request validators. Magic-byte verification is also enforced
/// by the storage service, since validators only see client-supplied metadata.
/// </summary>
public static class KycFileRules
{
    public static readonly string[] AllowedExtensions = { ".pdf", ".jpg", ".jpeg", ".png" };
    public const long MaxFileSizeBytes = 5 * 1024 * 1024;
    public const int MinDocumentCount = 1;
    public const int MaxDocumentCount = 3;

    public static bool HasAllowedExtension(IFormFile? file) =>
        file is not null &&
        AllowedExtensions.Contains(Path.GetExtension(file.FileName), StringComparer.OrdinalIgnoreCase);

    public static bool HasAllowedSize(IFormFile? file) =>
        file is not null && file.Length is > 0 and <= MaxFileSizeBytes;
}
