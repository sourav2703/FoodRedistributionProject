using System.Security.Cryptography;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.Common.Models;
using FoodRedistribution.Domain.Exceptions;

namespace FoodRedistribution.Infrastructure.Storage;

/// <summary>
/// Private, non-static KYC document storage under <c>App_Data/kyc-documents</c>.
/// Enforces extension allow-listing, a 5 MB cap, emptiness, and magic-byte signatures.
/// </summary>
public class LocalFileStorageService : IFileStorageService
{
    public const long MaxFileSizeBytes = 5 * 1024 * 1024;

    private static readonly IReadOnlyDictionary<string, string> AllowedTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".pdf"] = "application/pdf",
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png"
        };

    private readonly string _storageRoot;

    public LocalFileStorageService(string storageRoot)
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
            throw new DomainException("Only .pdf, .jpg, .jpeg, and .png files are allowed.")
            {
                Code = "INVALID_KYC_FILE"
            };
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;

        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxFileSizeBytes)
            {
                throw new DomainException("KYC documents must not exceed 5 MB.")
                {
                    Code = "KYC_FILE_TOO_LARGE"
                };
            }

            buffer.Write(chunk, 0, read);
        }

        if (buffer.Length == 0)
        {
            throw new DomainException("KYC documents must not be empty.")
            {
                Code = "KYC_FILE_EMPTY"
            };
        }

        var bytes = buffer.ToArray();
        ValidateMagicBytes(bytes, extension);

        var storedFileName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        var fullPath = Path.Combine(_storageRoot, storedFileName);

        await File.WriteAllBytesAsync(fullPath, bytes, cancellationToken);

        return new StoredFileResult(
            storedFileName,
            resolvedContentType,
            bytes.LongLength,
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }

    public Task<Stream> OpenReadAsync(string storedFileName, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveStoredPath(storedFileName);

        if (!File.Exists(fullPath))
        {
            throw new NotFoundException("KYC document file was not found.");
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

    private string ResolveStoredPath(string storedFileName)
    {
        var safeName = Path.GetFileName(storedFileName);
        var fullPath = Path.GetFullPath(Path.Combine(_storageRoot, safeName));
        var prefix = _storageRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        if (!fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("The requested KYC document path is invalid.")
            {
                Code = "INVALID_KYC_FILE_PATH"
            };
        }

        return fullPath;
    }

    private static void ValidateMagicBytes(byte[] bytes, string extension)
    {
        var valid = extension.ToLowerInvariant() switch
        {
            ".pdf" => bytes.Length >= 4 &&
                      bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46,
            ".jpg" or ".jpeg" => bytes.Length >= 3 &&
                                 bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
            ".png" => bytes.Length >= 4 &&
                      bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47,
            _ => false
        };

        if (!valid)
        {
            throw new DomainException("The uploaded file content does not match its allowed file type.")
            {
                Code = "INVALID_KYC_FILE"
            };
        }
    }
}
