using FoodRedistribution.Application.Common.Auditing;
using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.Common.Models;
using FoodRedistribution.Application.DTOs.Auth;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FoodRedistribution.Application.Features.Auth;

/// <summary>
/// Registration, login (password and email OTP), profile/security management, rotating refresh
/// tokens, profile lookup and KYC resubmission.
/// </summary>
public class AuthService
{
    private const string LoginOtpPurpose = "login";
    private const string PasswordResetOtpPurpose = "password-reset";
    private const string RegisterOtpPurpose = "register";

    private readonly IApplicationDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly IFileStorageService _fileStorage;
    private readonly IDateTimeProvider _clock;
    private readonly AuthOtpStore _otpStore;
    private readonly IEmailService _emailService;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IApplicationDbContext db,
        IPasswordHasher passwordHasher,
        ITokenService tokenService,
        IFileStorageService fileStorage,
        IDateTimeProvider clock,
        AuthOtpStore otpStore,
        IEmailService emailService,
        ILogger<AuthService> logger)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _fileStorage = fileStorage;
        _clock = clock;
        _otpStore = otpStore;
        _emailService = emailService;
        _logger = logger;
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

        // The email must be verified before any user row or KYC file is written.
        var otpResult = _otpStore.Verify(
            RegisterOtpPurpose,
            email,
            request.EmailOtpCode);

        if (otpResult != OtpVerificationResult.Verified)
        {
            throw new DomainException("Invalid or expired email verification OTP.")
            {
                Code = "REGISTER_OTP_INVALID"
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

    public async Task<UserProfileDto> UpdateProfileAsync(
        Guid userId,
        UpdateProfileRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.Users
            .Include(u => u.VerificationDocuments)
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new NotFoundException("User", userId);

        var phone = (request.PhoneNumber ?? string.Empty).Trim();
        if (phone.Length is < 1 or > 20)
        {
            throw new DomainException("Enter a phone number of up to 20 characters.")
            {
                Code = "INVALID_PHONE_NUMBER"
            };
        }

        var address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim();
        if (address is { Length: > 500 })
        {
            throw new DomainException("Address must be 500 characters or fewer.")
            {
                Code = "INVALID_ADDRESS"
            };
        }

        if (request.Latitude.HasValue ^ request.Longitude.HasValue)
        {
            throw new DomainException("Latitude and longitude must be supplied together.")
            {
                Code = "INVALID_COORDINATES"
            };
        }

        if (request.Latitude is < -90 or > 90 || request.Longitude is < -180 or > 180)
        {
            throw new DomainException("Coordinates are outside the valid range.")
            {
                Code = "INVALID_COORDINATES"
            };
        }

        var changedFields = new List<string>();
        var now = _clock.UtcNow;

        if (!string.Equals(user.PhoneNumber, phone, StringComparison.Ordinal))
        {
            user.PhoneNumber = phone;
            changedFields.Add("phoneNumber");
        }

        if (!string.Equals(user.Address, address, StringComparison.Ordinal))
        {
            user.Address = address;
            changedFields.Add("address");
        }

        if (request.Latitude.HasValue && request.Longitude.HasValue)
        {
            user.Latitude = request.Latitude.Value;
            user.Longitude = request.Longitude.Value;
            changedFields.Add("coordinates");
        }

        if (user.Role == UserRole.VerifiedNGO)
        {
            if (request.DistributingAgencyName is not null)
            {
                var agencyName = request.DistributingAgencyName.Trim();
                if (agencyName.Length is < 1 or > 200)
                {
                    throw new DomainException("Distributing agency name must be 1 to 200 characters.")
                    {
                        Code = "INVALID_AGENCY_NAME"
                    };
                }

                if (!string.Equals(user.DistributingAgencyName, agencyName, StringComparison.Ordinal))
                {
                    user.DistributingAgencyName = agencyName;
                    changedFields.Add("distributingAgencyName");
                }
            }

            if (request.MaxServingCapacity.HasValue)
            {
                if (request.MaxServingCapacity.Value <= 0)
                {
                    throw new DomainException("Maximum serving capacity must be greater than zero.")
                    {
                        Code = "INVALID_SERVING_CAPACITY"
                    };
                }

                if (user.MaxServingCapacity != request.MaxServingCapacity.Value)
                {
                    user.MaxServingCapacity = request.MaxServingCapacity.Value;
                    changedFields.Add("maxServingCapacity");
                }
            }
        }

        user.UpdatedAtUtc = now;

        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: user.Id,
            actorRole: user.Role.ToString(),
            action: "ProfileUpdated",
            entityType: nameof(User),
            entityId: user.Id,
            details: new { fields = changedFields },
            ipAddress: ipAddress,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);

        return UserProfileDto.FromEntity(user);
    }

    /// <summary>
    /// Verifies the current password, stores a new hash and revokes every other active refresh
    /// token. The caller's own refresh token (when supplied) remains valid.
    /// </summary>
    public async Task ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.Users
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new NotFoundException("User", userId);

        if (!_passwordHasher.Verify(request.CurrentPassword ?? string.Empty, user.PasswordHash))
        {
            throw new DomainException("The current password is incorrect.")
            {
                Code = "INVALID_CURRENT_PASSWORD"
            };
        }

        EnsurePasswordStrength(request.NewPassword);

        if (_passwordHasher.Verify(request.NewPassword, user.PasswordHash))
        {
            throw new DomainException("The new password must be different from the current password.")
            {
                Code = "PASSWORD_UNCHANGED"
            };
        }

        var now = _clock.UtcNow;
        user.PasswordHash = _passwordHasher.Hash(request.NewPassword);
        user.UpdatedAtUtc = now;

        var keepTokenHash = string.IsNullOrWhiteSpace(request.RefreshToken)
            ? null
            : _tokenService.HashRefreshToken(request.RefreshToken);

        var activeTokens = await _db.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        var revokedCount = 0;
        foreach (var token in activeTokens)
        {
            if (keepTokenHash is not null &&
                string.Equals(token.TokenHash, keepTokenHash, StringComparison.Ordinal))
            {
                continue;
            }

            token.RevokedAtUtc = now;
            token.RevokedByIp = ipAddress;
            token.UpdatedAtUtc = now;
            revokedCount++;
        }

        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: user.Id,
            actorRole: user.Role.ToString(),
            action: "PasswordChanged",
            entityType: nameof(User),
            entityId: user.Id,
            details: new { revokedSessions = revokedCount },
            ipAddress: ipAddress,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task LogoutAllAsync(
        Guid userId,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.Users
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new NotFoundException("User", userId);

        var now = _clock.UtcNow;
        var activeTokens = await _db.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.RevokedAtUtc = now;
            token.RevokedByIp = ipAddress;
            token.UpdatedAtUtc = now;
        }

        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: user.Id,
            actorRole: user.Role.ToString(),
            action: "LoggedOutAllDevices",
            entityType: nameof(User),
            entityId: user.Id,
            details: new { revokedSessions = activeTokens.Count },
            ipAddress: ipAddress,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Emails a five-minute, single-use registration verification OTP.</summary>
    public async Task<OtpDispatchResponse> RequestRegisterOtpAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(email);

        var exists = await _db.Users
            .AsNoTracking()
            .AnyAsync(u => u.Email == normalizedEmail, cancellationToken);

        if (exists)
        {
            throw new ConflictException("An account with this email already exists.")
            {
                Code = "EMAIL_ALREADY_REGISTERED"
            };
        }

        return await IssueOtpAsync(RegisterOtpPurpose, normalizedEmail, cancellationToken);
    }

    public async Task<OtpDispatchResponse> RequestLoginOtpAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(email);
        var user = await _db.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);

        if (user is null)
        {
            throw new NotFoundException("User", normalizedEmail)
            {
                Code = "ACCOUNT_NOT_FOUND"
            };
        }

        if (!user.IsActive)
        {
            throw new ForbiddenAccessException("This account has been deactivated. Contact an administrator.")
            {
                Code = "ACCOUNT_INACTIVE"
            };
        }

        return await IssueOtpAsync(LoginOtpPurpose, normalizedEmail, cancellationToken);
    }

    public async Task<AuthResponse> VerifyLoginOtpAsync(
        VerifyLoginOtpRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(request.Email);
        var user = await _db.Users
            .Include(u => u.VerificationDocuments)
            .SingleOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);

        if (user is null)
        {
            throw new UnauthorizedException("Invalid email or one-time code.")
            {
                Code = "INVALID_CREDENTIALS"
            };
        }

        VerifyOtpOrThrow(LoginOtpPurpose, normalizedEmail, request.OtpCode);

        if (!user.IsActive)
        {
            throw new ForbiddenAccessException("This account has been deactivated. Contact an administrator.")
            {
                Code = "ACCOUNT_INACTIVE"
            };
        }

        return await IssueTokenPairAsync(user, ipAddress, cancellationToken);
    }

    public async Task<OtpDispatchResponse> ForgotPasswordAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(email);
        var user = await _db.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);

        if (user is null)
        {
            throw new NotFoundException("User", normalizedEmail)
            {
                Code = "ACCOUNT_NOT_FOUND"
            };
        }

        if (!user.IsActive)
        {
            throw new ForbiddenAccessException("This account has been deactivated. Contact an administrator.")
            {
                Code = "ACCOUNT_INACTIVE"
            };
        }

        return await IssueOtpAsync(PasswordResetOtpPurpose, normalizedEmail, cancellationToken);
    }

    public async Task ResetPasswordAsync(
        ResetPasswordRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        var normalizedEmail = NormalizeEmail(request.Email);
        var user = await _db.Users
            .SingleOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken)
            ?? throw new NotFoundException("User", normalizedEmail)
            {
                Code = "ACCOUNT_NOT_FOUND"
            };

        VerifyOtpOrThrow(PasswordResetOtpPurpose, normalizedEmail, request.OtpCode);
        EnsurePasswordStrength(request.NewPassword);

        var now = _clock.UtcNow;
        user.PasswordHash = _passwordHasher.Hash(request.NewPassword);
        user.UpdatedAtUtc = now;

        await RevokeAllActiveTokensAsync(user.Id, ipAddress, now, cancellationToken);

        _db.AuditLogs.Add(AuditLogFactory.Create(
            actorUserId: user.Id,
            actorRole: user.Role.ToString(),
            action: "PasswordReset",
            entityType: nameof(User),
            entityId: user.Id,
            details: new { sessionsRevoked = true },
            ipAddress: ipAddress,
            createdAtUtc: now));

        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<OtpDispatchResponse> IssueOtpAsync(
        string purpose,
        string normalizedEmail,
        CancellationToken cancellationToken)
    {
        var (code, expiresAtUtc) = _otpStore.Issue(purpose, normalizedEmail);

        var subject = purpose switch
        {
            PasswordResetOtpPurpose => "Reset your Food Rescue India password",
            RegisterOtpPurpose => "Verify your Food Rescue India email",
            _ => "Your Food Rescue India sign-in code"
        };

        // The code leaves the server only through the configured SMTP provider. It is never
        // logged and never included in the HTTP response.
        await _emailService.SendOtpEmailAsync(
            normalizedEmail,
            subject,
            code,
            purpose,
            cancellationToken);

        _logger.LogInformation(
            "{Purpose} OTP emailed to {Email} (expires {ExpiresAtUtc:o}).",
            purpose,
            normalizedEmail,
            expiresAtUtc);

        return new OtpDispatchResponse(true, expiresAtUtc);
    }

    private void VerifyOtpOrThrow(string purpose, string normalizedEmail, string? code)
    {
        var result = _otpStore.Verify(purpose, normalizedEmail, code);

        if (result == OtpVerificationResult.Verified)
        {
            return;
        }

        var (message, errorCode) = result switch
        {
            OtpVerificationResult.TooManyAttempts => (
                "Too many incorrect attempts. Request a new one-time code.",
                "OTP_ATTEMPTS_EXCEEDED"),
            OtpVerificationResult.Expired => (
                "The one-time code has expired or was not requested. Request a new code.",
                "OTP_EXPIRED"),
            _ => ("The one-time code is incorrect.", "OTP_INVALID")
        };

        throw new DomainException(message) { Code = errorCode };
    }

    private static void EnsurePasswordStrength(string? password)
    {
        var value = password ?? string.Empty;

        if (value.Length < 8 ||
            value.Length > 128 ||
            !value.Any(char.IsUpper) ||
            !value.Any(char.IsLower) ||
            !value.Any(char.IsDigit))
        {
            throw new DomainException(
                "Password must be 8-128 characters and contain an uppercase letter, a lowercase letter and a digit.")
            {
                Code = "WEAK_PASSWORD"
            };
        }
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
