using FoodRedistribution.Application.Common.Auditing;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.Common.Models;
using FoodRedistribution.Application.DTOs.Auth;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Application.Features.Auth;

/// <summary>
/// Registration, login, rotating refresh tokens, profile lookup and KYC resubmission.
/// </summary>
public class AuthService
{
    private readonly IApplicationDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly IFileStorageService _fileStorage;
    private readonly IDateTimeProvider _clock;

    public AuthService(
        IApplicationDbContext db,
        IPasswordHasher passwordHasher,
        ITokenService tokenService,
        IFileStorageService fileStorage,
        IDateTimeProvider clock)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _fileStorage = fileStorage;
        _clock = clock;
    }

    public async Task<UserProfileDto> RegisterAsync(
        RegisterRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (request.Role is not (UserRole.FoodDonor or UserRole.VerifiedNGO))
        {
            throw new DomainException("Only FoodDonor and VerifiedNGO accounts may self-register.")
            {
                Code = "INVALID_REGISTRATION_ROLE"
            };
        }

        EnsureDocumentCount(request.Documents.Count);

        var email = NormalizeEmail(request.Email);
        var emailExists = await _db.Users.AnyAsync(u => u.Email == email, cancellationToken);
        if (emailExists)
        {
            throw new ConflictException("An account with this email already exists.")
            {
                Code = "EMAIL_ALREADY_REGISTERED"
            };
        }

        var now = _clock.UtcNow;
        var user = new User
        {
            FullName = request.FullName.Trim(),
            Email = email,
            PasswordHash = _passwordHasher.Hash(request.Password),
            PhoneNumber = request.PhoneNumber.Trim(),
            Role = request.Role,
            VerificationStatus = VerificationStatus.Pending,
            IsActive = true,
            HygieneScore = 100m,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            CreatedAtUtc = now
        };

        if (request.Role == UserRole.FoodDonor)
        {
            if (string.IsNullOrWhiteSpace(request.FssaiLicenseNumber))
            {
                throw new DomainException("Food donors must supply an FSSAI license number.")
                {
                    Code = "FSSAI_REQUIRED"
                };
            }

            user.FssaiLicenseNumber = request.FssaiLicenseNumber.Trim();
            user.TradeOrGstNumber = string.IsNullOrWhiteSpace(request.TradeOrGstNumber)
                ? null
                : request.TradeOrGstNumber.Trim();
        }
        else
        {
            if (string.IsNullOrWhiteSpace(request.NgoRegistrationNumber) ||
                string.IsNullOrWhiteSpace(request.DistributingAgencyName) ||
                request.MaxServingCapacity is not > 0)
            {
                throw new DomainException(
                    "NGOs must supply a registration number, distributing agency name, and a positive serving capacity.")
                {
                    Code = "NGO_DETAILS_REQUIRED"
                };
            }

            user.NgoRegistrationNumber = request.NgoRegistrationNumber.Trim();
            user.DistributingAgencyName = request.DistributingAgencyName.Trim();
            user.MaxServingCapacity = request.MaxServingCapacity;
        }

        var newDocuments = new List<VerificationDocument>();
        try
        {
            foreach (var file in request.Documents)
            {
                var document = await StoreDocumentAsync(user.Id, file, now, cancellationToken);
                newDocuments.Add(document);
                _db.VerificationDocuments.Add(document);
            }

            user.VerificationDocuments = newDocuments;
            _db.Users.Add(user);
            _db.AuditLogs.Add(AuditLogFactory.Create(
                actorUserId: user.Id,
                actorRole: user.Role.ToString(),
                action: "UserRegistered",
                entityType: nameof(User),
                entityId: user.Id,
                details: new { role = user.Role.ToString(), verificationStatus = user.VerificationStatus.ToString() },
                ipAddress: ipAddress,
                createdAtUtc: now));

            await _db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await DeleteStoredFilesBestEffortAsync(newDocuments, cancellationToken);
            throw;
        }

        return UserProfileDto.FromEntity(user);
    }

    public async Task<AuthResponse> LoginAsync(
        LoginRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var email = NormalizeEmail(request.Email);
        var user = await _db.Users
            .Include(u => u.VerificationDocuments)
            .SingleOrDefaultAsync(u => u.Email == email, cancellationToken);

        if (user is null || !_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            throw new UnauthorizedException("Invalid email or password.")
            {
                Code = "INVALID_CREDENTIALS"
            };
        }

        if (!user.IsActive)
        {
            throw new ForbiddenAccessException("This account has been deactivated. Contact an administrator.")
            {
                Code = "ACCOUNT_INACTIVE"
            };
        }

        return await IssueTokenPairAsync(user, ipAddress, cancellationToken);
    }

    public async Task<AuthResponse> RefreshAsync(
        string refreshToken,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var tokenHash = _tokenService.HashRefreshToken(refreshToken);
        var now = _clock.UtcNow;

        var storedToken = await _db.RefreshTokens
            .Include(t => t.User)
            .ThenInclude(u => u.VerificationDocuments)
            .SingleOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

        if (storedToken is null)
        {
            throw new UnauthorizedException("The refresh token is invalid.")
            {
                Code = "INVALID_REFRESH_TOKEN"
            };
        }

        if (storedToken.RevokedAtUtc is not null)
        {
            // A rotated token was replayed: revoke the whole active family for this user.
            await RevokeAllActiveTokensAsync(storedToken.UserId, ipAddress, now, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);

            throw new UnauthorizedException("The refresh token has already been used.")
            {
                Code = "REFRESH_TOKEN_REUSED"
            };
        }

        if (storedToken.ExpiresAtUtc <= now)
        {
            throw new UnauthorizedException("The refresh token has expired.")
            {
                Code = "REFRESH_TOKEN_EXPIRED"
            };
        }

        if (!storedToken.User.IsActive)
        {
            throw new ForbiddenAccessException("This account has been deactivated. Contact an administrator.")
            {
                Code = "ACCOUNT_INACTIVE"
            };
        }

        var newRefreshToken = _tokenService.CreateRefreshToken();
        var newRefreshTokenHash = _tokenService.HashRefreshToken(newRefreshToken);
        var newRefreshExpiresAtUtc = _tokenService.GetRefreshTokenExpiryUtc();

        storedToken.RevokedAtUtc = now;
        storedToken.RevokedByIp = ipAddress;
        storedToken.ReplacedByTokenHash = newRefreshTokenHash;
        storedToken.UpdatedAtUtc = now;

        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = storedToken.UserId,
            TokenHash = newRefreshTokenHash,
            ExpiresAtUtc = newRefreshExpiresAtUtc,
            CreatedByIp = ipAddress,
            CreatedAtUtc = now
        });

        await _db.SaveChangesAsync(cancellationToken);

        return new AuthResponse(
            _tokenService.CreateAccessToken(storedToken.User),
            _tokenService.GetAccessTokenExpiryUtc(),
            newRefreshToken,
            newRefreshExpiresAtUtc,
            UserProfileDto.FromEntity(storedToken.User));
    }

    public async Task LogoutAsync(
        Guid userId,
        string refreshToken,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var tokenHash = _tokenService.HashRefreshToken(refreshToken);
        var now = _clock.UtcNow;

        var storedToken = await _db.RefreshTokens
            .SingleOrDefaultAsync(
                t => t.TokenHash == tokenHash && t.UserId == userId,
                cancellationToken);

        if (storedToken is null || storedToken.RevokedAtUtc is not null)
        {
            return;
        }

        storedToken.RevokedAtUtc = now;
        storedToken.RevokedByIp = ipAddress;
        storedToken.UpdatedAtUtc = now;

        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<UserProfileDto> GetProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users
            .AsNoTracking()
            .Include(u => u.VerificationDocuments)
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new NotFoundException("User", userId);

        return UserProfileDto.FromEntity(user);
    }

    public async Task<UserProfileDto> ResubmitDocumentsAsync(
        Guid userId,
        ResubmitDocumentsRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        EnsureDocumentCount(request.Documents.Count);

        var user = await _db.Users
            .Include(u => u.VerificationDocuments)
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new NotFoundException("User", userId);

        if (user.VerificationStatus != VerificationStatus.Rejected)
        {
            throw new ForbiddenAccessException("Only rejected accounts may resubmit KYC documents.")
            {
                Code = "KYC_RESUBMISSION_NOT_ALLOWED"
            };
        }

        var now = _clock.UtcNow;
        var oldDocuments = user.VerificationDocuments.ToList();
        var newDocuments = new List<VerificationDocument>();

        try
        {
            foreach (var file in request.Documents)
            {
                var document = await StoreDocumentAsync(user.Id, file, now, cancellationToken);
                newDocuments.Add(document);
                _db.VerificationDocuments.Add(document);
            }

            _db.VerificationDocuments.RemoveRange(oldDocuments);

            user.VerificationStatus = VerificationStatus.Pending;
            user.RejectionReason = null;
            user.ReviewedByAdminId = null;
            user.ReviewedAtUtc = null;
            user.UpdatedAtUtc = now;

            _db.AuditLogs.Add(AuditLogFactory.Create(
                actorUserId: user.Id,
                actorRole: user.Role.ToString(),
                action: "KycResubmitted",
                entityType: nameof(User),
                entityId: user.Id,
                details: new { replacementDocumentCount = newDocuments.Count },
                ipAddress: ipAddress,
                createdAtUtc: now));

            await _db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await DeleteStoredFilesBestEffortAsync(newDocuments, cancellationToken);
            throw;
        }

        foreach (var oldDocument in oldDocuments)
        {
            try
            {
                await _fileStorage.DeleteAsync(oldDocument.StoredFileName, cancellationToken);
            }
            catch
            {
                // The database no longer references the file; a stale file is not worth failing the request.
            }
        }

        return UserProfileDto.FromEntity(user, newDocuments);
    }

    private async Task<AuthResponse> IssueTokenPairAsync(
        User user,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var refreshToken = _tokenService.CreateRefreshToken();
        var refreshTokenExpiresAtUtc = _tokenService.GetRefreshTokenExpiryUtc();

        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = _tokenService.HashRefreshToken(refreshToken),
            ExpiresAtUtc = refreshTokenExpiresAtUtc,
            CreatedByIp = ipAddress,
            CreatedAtUtc = now
        });

        await _db.SaveChangesAsync(cancellationToken);

        return new AuthResponse(
            _tokenService.CreateAccessToken(user),
            _tokenService.GetAccessTokenExpiryUtc(),
            refreshToken,
            refreshTokenExpiresAtUtc,
            UserProfileDto.FromEntity(user));
    }

    private async Task RevokeAllActiveTokensAsync(
        Guid userId,
        string? ipAddress,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var activeTokens = await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.RevokedAtUtc = now;
            token.RevokedByIp = ipAddress;
            token.UpdatedAtUtc = now;
        }
    }

    private async Task<VerificationDocument> StoreDocumentAsync(
        Guid userId,
        Microsoft.AspNetCore.Http.IFormFile file,
        DateTime now,
        CancellationToken cancellationToken)
    {
        if (file.Length <= 0)
        {
            throw new DomainException("KYC documents must not be empty.")
            {
                Code = "KYC_FILE_EMPTY"
            };
        }

        await using var stream = file.OpenReadStream();
        var stored = await _fileStorage.SaveAsync(file.FileName, file.ContentType, stream, cancellationToken);

        return new VerificationDocument
        {
            UserId = userId,
            OriginalFileName = SanitizeOriginalFileName(file.FileName),
            StoredFileName = stored.StoredFileName,
            ContentType = stored.ContentType,
            FileSizeBytes = stored.FileSizeBytes,
            Sha256Hash = stored.Sha256Hash,
            CreatedAtUtc = now
        };
    }

    private async Task DeleteStoredFilesBestEffortAsync(
        IEnumerable<VerificationDocument> documents,
        CancellationToken cancellationToken)
    {
        foreach (var document in documents)
        {
            try
            {
                await _fileStorage.DeleteAsync(document.StoredFileName, cancellationToken);
            }
            catch
            {
                // Best effort cleanup; the original error is more important.
            }
        }
    }

    private static void EnsureDocumentCount(int count)
    {
        if (count is < 1 or > 3)
        {
            throw new DomainException("Upload between 1 and 3 KYC documents.")
            {
                Code = "KYC_DOCUMENT_COUNT_INVALID"
            };
        }
    }

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static string SanitizeOriginalFileName(string originalFileName)
    {
        var name = Path.GetFileName(originalFileName);
        if (string.IsNullOrWhiteSpace(name))
        {
            name = "kyc-document";
        }

        return name.Length <= 260 ? name : name[^260..];
    }
}
