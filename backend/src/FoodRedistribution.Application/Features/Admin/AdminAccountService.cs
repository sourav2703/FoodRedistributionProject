using FoodRedistribution.Application.Common.Auditing;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.Common.Models;
using FoodRedistribution.Application.DTOs.Auth;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Application.Features.Admin;

/// <summary>Admin governance of accounts, KYC review and activation state.</summary>
public class AdminAccountService
{
    private readonly IApplicationDbContext _db;
    private readonly IFileStorageService _fileStorage;
    private readonly IDateTimeProvider _clock;

    public AdminAccountService(
        IApplicationDbContext db,
        IFileStorageService fileStorage,
        IDateTimeProvider clock)
    {
        _db = db;
        _fileStorage = fileStorage;
        _clock = clock;
    }

    public async Task<IReadOnlyList<UserProfileDto>> GetAccountsAsync(
        VerificationStatus? verificationStatus,
        UserRole? role,
        bool? isActive,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Users
            .AsNoTracking()
            .Include(u => u.VerificationDocuments)
            .AsQueryable();

        if (verificationStatus.HasValue)
        {
            query = query.Where(u => u.VerificationStatus == verificationStatus.Value);
        }

        if (role.HasValue)
        {
            query = query.Where(u => u.Role == role.Value);
        }

        if (isActive.HasValue)
        {
            query = query.Where(u => u.IsActive == isActive.Value);
        }

        var users = await query
            .OrderByDescending(u => u.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return users.Select(UserProfileDto.FromEntity).ToList();
    }

    public async Task<KycDocumentStream> GetDocumentAsync(
        Guid userId,
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        var document = await _db.VerificationDocuments
            .AsNoTracking()
            .SingleOrDefaultAsync(
                d => d.Id == documentId && d.UserId == userId,
                cancellationToken)
            ?? throw new NotFoundException("Verification document", documentId);

        var content = await _fileStorage.OpenReadAsync(document.StoredFileName, cancellationToken);

        return new KycDocumentStream(content, document.ContentType, document.OriginalFileName);
    }

    public async Task<UserProfileDto> ApproveAsync(
        Guid userId,
        Guid adminId,
        string? adminRole,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var user = await LoadUserAsync(userId, cancellationToken);
        var now = _clock.UtcNow;

        user.VerificationStatus = VerificationStatus.Approved;
        user.RejectionReason = null;
        user.ReviewedByAdminId = adminId;
        user.ReviewedAtUtc = now;
        user.UpdatedAtUtc = now;

        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: adminId,
            actorRole: adminRole,
            action: "UserApproved",
            entityType: nameof(User),
            entityId: user.Id,
            details: new { role = user.Role.ToString() },
            ipAddress: ipAddress,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);
        return UserProfileDto.FromEntity(user);
    }

    public async Task<UserProfileDto> RejectAsync(
        Guid userId,
        string reason,
        Guid adminId,
        string? adminRole,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("A rejection reason is required.")
            {
                Code = "REJECTION_REASON_REQUIRED"
            };
        }

        var user = await LoadUserAsync(userId, cancellationToken);
        var now = _clock.UtcNow;

        user.VerificationStatus = VerificationStatus.Rejected;
        user.RejectionReason = reason.Trim();
        user.ReviewedByAdminId = adminId;
        user.ReviewedAtUtc = now;
        user.UpdatedAtUtc = now;

        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: adminId,
            actorRole: adminRole,
            action: "UserRejected",
            entityType: nameof(User),
            entityId: user.Id,
            details: new { reason = user.RejectionReason },
            ipAddress: ipAddress,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);
        return UserProfileDto.FromEntity(user);
    }

    public async Task<UserProfileDto> ToggleActiveAsync(
        Guid userId,
        Guid adminId,
        string? adminRole,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var user = await LoadUserAsync(userId, cancellationToken);
        var now = _clock.UtcNow;

        user.IsActive = !user.IsActive;
        user.UpdatedAtUtc = now;

        if (!user.IsActive)
        {
            var activeTokens = await _db.RefreshTokens
                .Where(t => t.UserId == user.Id && t.RevokedAtUtc == null)
                .ToListAsync(cancellationToken);

            foreach (var token in activeTokens)
            {
                token.RevokedAtUtc = now;
                token.RevokedByIp = ipAddress;
                token.UpdatedAtUtc = now;
            }
        }

        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: adminId,
            actorRole: adminRole,
            action: user.IsActive ? "UserActivated" : "UserDeactivated",
            entityType: nameof(User),
            entityId: user.Id,
            details: new { isActive = user.IsActive },
            ipAddress: ipAddress,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);
        return UserProfileDto.FromEntity(user);
    }

    private async Task<User> LoadUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await _db.Users
            .Include(u => u.VerificationDocuments)
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken)
        ?? throw new NotFoundException("User", userId);
}
