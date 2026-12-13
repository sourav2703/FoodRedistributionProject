using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Domain.Exceptions;

namespace FoodRedistribution.Infrastructure.Storage;

/// <summary>
/// Saves pickup proofs under <c>wwwroot/uploads/proofs</c> so they can be served by
/// <c>UseStaticFiles</c>. Extension, MIME and magic bytes are validated, capped at 5 MB.
/// </summary>
public sealed class LocalPickupProofStorage : IPickupProofStorage
{
    public const long MaxFileSizeBytes = 5 * 1024 * 1024;

    private static readonly IReadOnlyDictionary<string, string> AllowedTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".webp"] = "image/webp"
        };

    private readonly string _storageRoot;

    public LocalPickupProofStorage(string storageRoot)
    {
        _storageRoot = Path.GetFullPath(storageRoot);
        Directory.CreateDirectory(_storageRoot);
    }

    public async Task<string> SaveAsync(
        string originalFileName,
        string contentType,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(originalFileName);

        if (string.IsNullOrWhiteSpace(extension) ||
            !AllowedTypes.ContainsKey(extension))
        {
            throw new DomainException("Pickup proof must be a JPG, PNG, or WebP image.")
            {
                Code = "INVALID_PICKUP_PROOF"
            };
        }

        if (!string.IsNullOrWhiteSpace(contentType) &&
            !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("The pickup proof must be an image.")
            {
                Code = "INVALID_PICKUP_PROOF"
            };
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;

        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxFileSizeBytes)
            {
                throw new DomainException("Pickup proof must not exceed 5 MB.")
                {
                    Code = "PICKUP_PROOF_TOO_LARGE"
                };
            }

            buffer.Write(chunk, 0, read);
        }

        if (buffer.Length == 0)
        {
            throw new DomainException("The pickup proof is empty.")
            {
                Code = "PICKUP_PROOF_EMPTY"
            };
        }

        var bytes = buffer.ToArray();
        ValidateMagicBytes(bytes, extension);

        var storedFileName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        await File.WriteAllBytesAsync(
            Path.Combine(_storageRoot, storedFileName),
            bytes,
            cancellationToken);

        return $"/uploads/proofs/{storedFileName}";
    }

    private static void ValidateMagicBytes(byte[] bytes, string extension)
    {
        var valid = extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => bytes.Length >= 3 &&
                                 bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
            ".png" => bytes.Length >= 4 &&
                      bytes[0] == 0x89 && bytes[1] == 0x50
                      && bytes[2] == 0x4E && bytes[3] == 0x47,
            ".webp" => bytes.Length >= 12 &&
                       bytes[0] == 0x52 && bytes[1] == 0x49
                       && bytes[2] == 0x46 && bytes[3] == 0x46
                       && bytes[8] == 0x57 && bytes[9] == 0x45
                       && bytes[10] == 0x42 && bytes[11] == 0x50,
            _ => false
        };

        if (!valid)
        {
            throw new DomainException("The pickup proof content does not match its file type.")
            {
                Code = "INVALID_PICKUP_PROOF"
            };
        }
    }
}
