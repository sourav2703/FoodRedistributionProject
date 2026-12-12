using FoodRedistribution.Domain.Entities;

namespace FoodRedistribution.Application.DTOs.Auth;

public sealed record VerificationDocumentDto(
    Guid Id,
    string OriginalFileName,
    string ContentType,
    long FileSizeBytes,
    string Sha256Hash,
    DateTime UploadedAtUtc)
{
    public static VerificationDocumentDto FromEntity(VerificationDocument document) =>
        new(
            document.Id,
            document.OriginalFileName,
            document.ContentType,
            document.FileSizeBytes,
            document.Sha256Hash,
            document.CreatedAtUtc);
}
