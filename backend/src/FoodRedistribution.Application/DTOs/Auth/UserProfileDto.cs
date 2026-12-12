using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Application.DTOs.Auth;

public sealed record UserProfileDto(
    Guid Id,
    string FullName,
    string Email,
    string PhoneNumber,
    string? Address,
    UserRole Role,
    VerificationStatus VerificationStatus,
    bool IsActive,
    string? RejectionReason,
    decimal HygieneScore,
    string? FssaiLicenseNumber,
    string? TradeOrGstNumber,
    string? NgoRegistrationNumber,
    string? DistributingAgencyName,
    int? MaxServingCapacity,
    double? Latitude,
    double? Longitude,
    DateTime CreatedAtUtc,
    Guid? ReviewedByAdminId,
    DateTime? ReviewedAtUtc,
    IReadOnlyList<VerificationDocumentDto> Documents)
{
    public static UserProfileDto FromEntity(User user) =>
        FromEntity(user, user.VerificationDocuments);

    public static UserProfileDto FromEntity(User user, IEnumerable<VerificationDocument> documents) =>
        new(
            user.Id,
            user.FullName,
            user.Email,
            user.PhoneNumber,
            user.Address,
            user.Role,
            user.VerificationStatus,
            user.IsActive,
            user.RejectionReason,
            user.HygieneScore,
            user.FssaiLicenseNumber,
            user.TradeOrGstNumber,
            user.NgoRegistrationNumber,
            user.DistributingAgencyName,
            user.MaxServingCapacity,
            user.Latitude,
            user.Longitude,
            user.CreatedAtUtc,
            user.ReviewedByAdminId,
            user.ReviewedAtUtc,
            documents
                .OrderBy(d => d.CreatedAtUtc)
                .Select(VerificationDocumentDto.FromEntity)
                .ToList());
}
