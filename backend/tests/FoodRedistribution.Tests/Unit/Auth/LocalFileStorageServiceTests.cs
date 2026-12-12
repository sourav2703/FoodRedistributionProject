using System.Text;
using FluentAssertions;
using FoodRedistribution.Domain.Exceptions;
using FoodRedistribution.Infrastructure.Storage;

namespace FoodRedistribution.Tests.Unit.Auth;

public class LocalFileStorageServiceTests : IDisposable
{
    private static readonly byte[] PdfMagic = { 0x25, 0x50, 0x44, 0x46 };
    private static readonly byte[] PngMagic = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly byte[] JpegMagic = { 0xFF, 0xD8, 0xFF, 0xE0 };

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "foodrescue-unit", Guid.NewGuid().ToString("N"));

    private readonly LocalFileStorageService _storage;

    public LocalFileStorageServiceTests()
    {
        _storage = new LocalFileStorageService(_root);
    }

    [Fact]
    public async Task SaveAsync_ValidPdf_StoresFileOutsideStaticRootWithHash()
    {
        var bytes = PdfMagic.Concat(Encoding.ASCII.GetBytes("-1.4\ncontent")).ToArray();

        var result = await _storage.SaveAsync(
            "license.pdf",
            "application/pdf",
            new MemoryStream(bytes));

        result.ContentType.Should().Be("application/pdf");
        result.FileSizeBytes.Should().Be(bytes.Length);
        result.Sha256Hash.Should().HaveLength(64);
        result.StoredFileName.Should().EndWith(".pdf");

        var storedPath = Path.Combine(_root, result.StoredFileName);
        File.Exists(storedPath).Should().BeTrue();
        (await File.ReadAllBytesAsync(storedPath)).Should().Equal(bytes);

        using var stream = await _storage.OpenReadAsync(result.StoredFileName);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        copy.ToArray().Should().Equal(bytes);
    }

    [Theory]
    [InlineData("photo.png", "image/png")]
    [InlineData("photo.jpg", "image/jpeg")]
    [InlineData("photo.jpeg", "image/jpeg")]
    public async Task SaveAsync_AcceptsMagicBytesForAllowedImageTypes(string fileName, string contentType)
    {
        var magic = fileName.EndsWith(".png") ? PngMagic : JpegMagic;
        var bytes = magic.Concat(new byte[] { 0x00, 0x01, 0x02 }).ToArray();

        var result = await _storage.SaveAsync(fileName, contentType, new MemoryStream(bytes));

        result.ContentType.Should().Be(contentType);
    }

    [Fact]
    public async Task SaveAsync_RejectsUnsupportedExtension()
    {
        var act = () => _storage.SaveAsync(
            "malware.exe",
            "application/octet-stream",
            new MemoryStream(new byte[] { 0x4D, 0x5A }));

        await act.Should().ThrowAsync<DomainException>()
            .Where(e => e.Code == "INVALID_KYC_FILE");
    }

    [Fact]
    public async Task SaveAsync_RejectsExtensionWithMismatchedMagicBytes()
    {
        // Valid extension, but the bytes are plain text rather than a PDF signature.
        var act = () => _storage.SaveAsync(
            "license.pdf",
            "application/pdf",
            new MemoryStream(Encoding.ASCII.GetBytes("not a pdf at all")));

        await act.Should().ThrowAsync<DomainException>()
            .Where(e => e.Code == "INVALID_KYC_FILE");
    }

    [Fact]
    public async Task SaveAsync_RejectsFilesLargerThanFiveMegabytes()
    {
        var oversized = new byte[LocalFileStorageService.MaxFileSizeBytes + 1];
        PdfMagic.CopyTo(oversized, 0);

        var act = () => _storage.SaveAsync(
            "huge.pdf",
            "application/pdf",
            new MemoryStream(oversized));

        await act.Should().ThrowAsync<DomainException>()
            .Where(e => e.Code == "KYC_FILE_TOO_LARGE");
    }

    [Fact]
    public async Task SaveAsync_RejectsEmptyFile()
    {
        var act = () => _storage.SaveAsync(
            "empty.pdf",
            "application/pdf",
            new MemoryStream());

        await act.Should().ThrowAsync<DomainException>()
            .Where(e => e.Code == "KYC_FILE_EMPTY");
    }

    [Fact]
    public async Task DeleteAsync_RemovesStoredFile()
    {
        var path = Path.Combine(_root, "manual.txt");
        await File.WriteAllTextAsync(path, "x");

        await _storage.DeleteAsync("manual.txt");

        File.Exists(path).Should().BeFalse();
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}
