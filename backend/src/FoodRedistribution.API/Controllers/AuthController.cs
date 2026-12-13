using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.DTOs.Auth;
using FoodRedistribution.Application.Features.Auth;
using FoodRedistribution.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FoodRedistribution.API.Controllers;

[ApiController]
[Route("api/auth")]
[Produces("application/json")]
public class AuthController : ControllerBase
{
    private readonly AuthService _authService;
    private readonly ICurrentUserService _currentUser;

    public AuthController(
        AuthService authService,
        ICurrentUserService currentUser)
    {
        _authService = authService;
        _currentUser = currentUser;
    }

    /// <summary>Multipart registration for FoodDonor or VerifiedNGO accounts, including KYC uploads.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status201Created)]
    [RequestSizeLimit(20 * 1024 * 1024)]
    public async Task<ActionResult<UserProfileDto>> Register(
        [FromForm] RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var profile = await _authService.RegisterAsync(request, _currentUser.IpAddress, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, profile);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthResponse>> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _authService.LoginAsync(request, _currentUser.IpAddress, cancellationToken);
        return Ok(response);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthResponse>> Refresh(
        [FromBody] RefreshTokenRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _authService.RefreshAsync(
            request.RefreshToken,
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(response);
    }

    /// <summary>Emails a registration verification OTP, refusing emails that already exist.</summary>
    [HttpPost("request-register-otp")]
    [AllowAnonymous]
    [EnableRateLimiting("otp-policy")]
    [ProducesResponseType(typeof(OtpDispatchResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<OtpDispatchResponse>> RequestRegisterOtp(
        [FromBody] RequestLoginOtpRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _authService.RequestRegisterOtpAsync(
            request.Email,
            cancellationToken);

        return Ok(result);
    }

    /// <summary>Emails a five-minute, single-use login OTP. Rate limited per IP.</summary>
    [HttpPost("request-login-otp")]
    [AllowAnonymous]
    [EnableRateLimiting("otp-policy")]
    [ProducesResponseType(typeof(OtpDispatchResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<OtpDispatchResponse>> RequestLoginOtp(
        [FromBody] RequestLoginOtpRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _authService.RequestLoginOtpAsync(
            request.Email,
            cancellationToken);

        return Ok(result);
    }

    /// <summary>Exchanges a valid login OTP for the same JWT/refresh pair as password login.</summary>
    [HttpPost("verify-login-otp")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthResponse>> VerifyLoginOtp(
        [FromBody] VerifyLoginOtpRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _authService.VerifyLoginOtpAsync(
            request,
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(response);
    }

    /// <summary>Emails a five-minute password-reset OTP. Rate limited per IP.</summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("otp-policy")]
    [ProducesResponseType(typeof(OtpDispatchResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<OtpDispatchResponse>> ForgotPassword(
        [FromBody] ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _authService.ForgotPasswordAsync(
            request.Email,
            cancellationToken);

        return Ok(result);
    }

    /// <summary>Resets the password after OTP verification and revokes every active session.</summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        await _authService.ResetPasswordAsync(
            request,
            _currentUser.IpAddress,
            cancellationToken);

        return NoContent();
    }

    [HttpPost("logout")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(
        [FromBody] LogoutRequest request,
        CancellationToken cancellationToken)
    {
        await _authService.LogoutAsync(
            CurrentUserId(),
            request.RefreshToken,
            _currentUser.IpAddress,
            cancellationToken);

        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserProfileDto>> Me(CancellationToken cancellationToken)
    {
        var profile = await _authService.GetProfileAsync(CurrentUserId(), cancellationToken);
        return Ok(profile);
    }

    /// <summary>Updates phone, address, coordinates and NGO agency/capacity.</summary>
    [HttpPut("profile")]
    [Authorize]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserProfileDto>> UpdateProfile(
        [FromBody] UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        var profile = await _authService.UpdateProfileAsync(
            CurrentUserId(),
            request,
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(profile);
    }

    /// <summary>
    /// Changes the password and revokes every other active refresh token. Pass the caller's
    /// current refresh token to keep this device signed in.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        await _authService.ChangePasswordAsync(
            CurrentUserId(),
            request,
            _currentUser.IpAddress,
            cancellationToken);

        return NoContent();
    }

    /// <summary>Signs the account out everywhere by revoking all active refresh tokens.</summary>
    [HttpPost("logout-all")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> LogoutAll(CancellationToken cancellationToken)
    {
        await _authService.LogoutAllAsync(
            CurrentUserId(),
            _currentUser.IpAddress,
            cancellationToken);

        return NoContent();
    }

    /// <summary>Allows a Rejected account to upload replacement KYC documents.</summary>
    [HttpPost("resubmit-documents")]
    [Authorize]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    [RequestSizeLimit(20 * 1024 * 1024)]
    public async Task<ActionResult<UserProfileDto>> ResubmitDocuments(
        [FromForm] ResubmitDocumentsRequest request,
        CancellationToken cancellationToken)
    {
        var profile = await _authService.ResubmitDocumentsAsync(
            CurrentUserId(),
            request,
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(profile);
    }

    private Guid CurrentUserId() =>
        _currentUser.UserId
        ?? throw new UnauthorizedException("The access token does not contain a valid user identifier.")
        {
            Code = "INVALID_TOKEN"
        };
}
