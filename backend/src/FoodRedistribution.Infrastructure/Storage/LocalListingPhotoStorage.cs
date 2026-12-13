using System.Security.Cryptography;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.Common.Models;
using FoodRedistribution.Domain.Exceptions;

namespace FoodRedistribution.Infrastructure.Storage;

/// <summary>
/// Private listing-photo storage under <c>App_Data/listing-photos</c>. Free local disk only:
/// JPEG, PNG and WebP up to 5 MB, verified by extension, MIME and magic bytes.
/// </summary>
public sealed class LocalListingPhotoStorage : IListingPhotoStorage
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

    public LocalListingPhotoStorage(string storageRoot)
    {
        _storageRoot = Path.GetFullPath(storageRoot);
        Directory.CreateDirectory(_storageRoot);
    }

    public async Task<StoredFileResult> SaveAsync(
        string originalFileName,
        string contentType,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(originalFileName);
        if (string.IsNullOrWhiteSpace(extension) ||
            !AllowedTypes.TryGetValue(extension, out var resolvedContentType))
        {
            throw new DomainException("Only JPG, PNG, and WebP food photos are allowed.")
            {
                Code = "INVALID_LISTING_PHOTO"
            };
        }

        if (!string.IsNullOrWhiteSpace(contentType) &&
            !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("The uploaded food photo must be an image.")
            {
                Code = "INVALID_LISTING_PHOTO"
            };
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;

        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxFileSizeBytes)
            {
                throw new DomainException("Food photos must not exceed 5 MB.")
                {
                    Code = "LISTING_PHOTO_TOO_LARGE"
                };
            }

            buffer.Write(chunk, 0, read);
        }

        if (buffer.Length == 0)
        {
            throw new DomainException("The uploaded food photo is empty.")
            {
                Code = "LISTING_PHOTO_EMPTY"
            };
        }

        var bytes = buffer.ToArray();
        ValidateMagicBytes(bytes, extension);

        var storedFileName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        await File.WriteAllBytesAsync(
            Path.Combine(_storageRoot, storedFileName),
            bytes,
            cancellationToken);

        return new StoredFileResult(
            storedFileName,
            resolvedContentType,
            bytes.LongLength,
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }

    public Task<Stream> OpenReadAsync(
        string storedFileName,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveStoredPath(storedFileName);

        if (!File.Exists(fullPath))
        {
            throw new NotFoundException("Listing photo was not found.");
        }

        Stream stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 4096,
            useAsync: true);

        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string storedFileName, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveStoredPath(storedFileName);

        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    public string GetContentType(string storedFileName)
    {
        var extension = Path.GetExtension(storedFileName);

        return AllowedTypes.TryGetValue(extension, out var contentType)
            ? contentType
            : "application/octet-stream";
    }

    private string ResolveStoredPath(string storedFileName)
    {
        var safeName = Path.GetFileName(storedFileName);
        var fullPath = Path.GetFullPath(Path.Combine(_storageRoot, safeName));
        var prefix = _storageRoot.TrimEnd(Path.DirectorySeparatorChar)
                     + Path.DirectorySeparatorChar;

        if (!fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("The requested listing photo path is invalid.")
            {
                Code = "INVALID_LISTING_PHOTO_PATH"
            };
        }

        return fullPath;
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
            throw new DomainException("The food photo content does not match its file type.")
            {
                Code = "INVALID_LISTING_PHOTO"
            };
        }
    }
}
