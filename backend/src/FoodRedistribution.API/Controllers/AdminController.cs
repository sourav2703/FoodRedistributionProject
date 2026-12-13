using FoodRedistribution.Application.Common.Interfaces;
using FoodRedistribution.Application.Common.Models;
using FoodRedistribution.Application.DTOs.Admin;
using FoodRedistribution.Application.DTOs.Auth;
using FoodRedistribution.Application.Features.Admin;
using FoodRedistribution.API.Services;
using FoodRedistribution.Domain.Enums;
using FoodRedistribution.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace FoodRedistribution.API.Controllers;

[ApiController]
[Route("api/admin/accounts")]
[Authorize(Roles = "Admin")]
[Produces("application/json")]
public class AdminController : ControllerBase
{
    private const string AdminRole = "Admin";

    private const string XlsxContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly AdminAccountService _adminAccountService;
    private readonly AdminAnalyticsService _adminAnalyticsService;
    private readonly AdminListingService _adminListingService;
    private readonly ExcelExportService _excelExportService;
    private readonly ICurrentUserService _currentUser;

    public AdminController(
        AdminAccountService adminAccountService,
        AdminAnalyticsService adminAnalyticsService,
        AdminListingService adminListingService,
        ExcelExportService excelExportService,
        ICurrentUserService currentUser)
    {
        _adminAccountService = adminAccountService;
        _adminAnalyticsService = adminAnalyticsService;
        _adminListingService = adminListingService;
        _excelExportService = excelExportService;
        _currentUser = currentUser;
    }

    /// <summary>Lists accounts with KYC metadata, optionally filtered by verification status and role.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<UserProfileDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<UserProfileDto>>> GetAccounts(
        [FromQuery] VerificationStatus? verificationStatus,
        [FromQuery] UserRole? role,
        [FromQuery] bool? isActive,
        CancellationToken cancellationToken)
    {
        var accounts = await _adminAccountService.GetAccountsAsync(
            verificationStatus,
            role,
            isActive,
            cancellationToken);

        return Ok(accounts);
    }

    /// <summary>Streams a private KYC document inline for admin preview.</summary>
    [HttpGet("{userId:guid}/documents/{docId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDocument(
        Guid userId,
        Guid docId,
        CancellationToken cancellationToken)
    {
        var document = await _adminAccountService.GetDocumentAsync(userId, docId, cancellationToken);

        Response.Headers[HeaderNames.CacheControl] = "no-store";
        Response.Headers[HeaderNames.ContentDisposition] =
            new ContentDispositionHeaderValue("inline")
            {
                FileNameStar = document.OriginalFileName
            }.ToString();

        return File(document.Content, document.ContentType);
    }

    [HttpPost("{userId:guid}/approve")]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserProfileDto>> Approve(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var profile = await _adminAccountService.ApproveAsync(
            userId,
            CurrentAdminId(),
            AdminRole,
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(profile);
    }

    [HttpPost("{userId:guid}/reject")]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserProfileDto>> Reject(
        Guid userId,
        [FromBody] RejectAccountRequest request,
        CancellationToken cancellationToken)
    {
        var profile = await _adminAccountService.RejectAsync(
            userId,
            request.Reason,
            CurrentAdminId(),
            AdminRole,
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(profile);
    }

    /// <summary>Toggles activation; deactivation immediately revokes all refresh tokens.</summary>
    [HttpPost("{userId:guid}/toggle-active")]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserProfileDto>> ToggleActive(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var profile = await _adminAccountService.ToggleActiveAsync(
            userId,
            CurrentAdminId(),
            AdminRole,
            _currentUser.IpAddress,
            cancellationToken);

        return Ok(profile);
    }

    /// <summary>
    /// Newest-first directory of every listing with donor identity, remaining/total servings,
    /// expiry, status and reservation count. Optional status, category and free-text filters.
    /// </summary>
    [HttpGet("/api/admin/listings")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminListingDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AdminListingDto>>> GetListings(
        [FromQuery] ListingStatus? status,
        [FromQuery] FoodCategory? category,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var listings = await _adminListingService.GetListingsAsync(
            status,
            category,
            search,
            cancellationToken);

        return Ok(listings);
    }

    /// <summary>Chart.js-ready waste-mitigation dashboard metrics.</summary>
    [HttpGet("/api/admin/analytics")]
    [ProducesResponseType(typeof(AdminAnalyticsDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminAnalyticsDto>> GetAnalytics(
        CancellationToken cancellationToken)
    {
        var analytics = await _adminAnalyticsService.GetAnalyticsAsync(cancellationToken);
        return Ok(analytics);
    }

    /// <summary>Read-only, newest-first audit trail with filters and paging.</summary>
    [HttpGet("/api/admin/audit-logs")]
    [ProducesResponseType(typeof(PagedResult<AuditLogDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> GetAuditLogs(
        [FromQuery] string? action,
        [FromQuery] string? entityType,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var logs = await _adminAnalyticsService.GetAuditLogsAsync(
            action,
            entityType,
            search,
            page,
            pageSize,
            cancellationToken);

        return Ok(logs);
    }

    /// <summary>Styled multi-sheet Excel workbook of the analytics snapshot and every listing.</summary>
    [HttpGet("/api/admin/analytics/export-excel")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportAnalyticsExcel(CancellationToken cancellationToken)
    {
        var analytics = await _adminAnalyticsService.GetAnalyticsAsync(cancellationToken);
        var listings = await _adminListingService.GetListingsAsync(
            status: null,
            category: null,
            search: null,
            cancellationToken: cancellationToken);

        var workbook = _excelExportService.BuildAnalyticsWorkbook(analytics, listings);
        var fileName = $"FoodRescueIndia-Analytics-{DateTime.UtcNow:yyyyMMdd}.xlsx";

        return File(workbook, XlsxContentType, fileName);
    }

    /// <summary>Styled Excel workbook of the current audit-log filters.</summary>
    [HttpGet("/api/admin/audit-logs/export-excel")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportAuditLogsExcel(
        [FromQuery] string? action,
        [FromQuery] string? entityType,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var logs = await _adminAnalyticsService.GetAuditLogsForExportAsync(
            action,
            entityType,
            search,
            cancellationToken);

        var workbook = _excelExportService.BuildAuditLogWorkbook(logs);
        var fileName = $"FoodRescueIndia-AuditLogs-{DateTime.UtcNow:yyyyMMdd}.xlsx";

        return File(workbook, XlsxContentType, fileName);
    }

    private Guid CurrentAdminId() =>
        _currentUser.UserId
        ?? throw new UnauthorizedException("The access token does not contain a valid admin identifier.")
        {
            Code = "INVALID_TOKEN"
        };
}
