using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using FoodRedistribution.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Tests.Integration.Endpoints;

[Collection(ApiCollection.Name)]
public class AdminEndpointsTests
{
    private readonly ApiFactory _factory;

    public AdminEndpointsTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Approve_Reject_And_ToggleActive_GovernanceWorkflow()
    {
        var adminId = await _factory.EnsureAdminAsync();
        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Pending);
        using var adminClient = await CreateAdminClientAsync();

        var approve = await adminClient.PostAsync($"/api/admin/accounts/{donor.Id}/approve", null);
        approve.StatusCode.Should().Be(HttpStatusCode.OK);
        var approved = await ApiTestHelpers.ReadJsonAsync(approve);
        ApiTestHelpers.GetString(approved, "verificationStatus").Should().Be("Approved");
        ApiTestHelpers.GetGuid(approved, "reviewedByAdminId").Should().Be(adminId);
        approved.GetProperty("reviewedAtUtc").ValueKind.Should().NotBe(JsonValueKind.Null);

        var reject = await adminClient.PostAsJsonAsync(
            $"/api/admin/accounts/{donor.Id}/reject",
            new { reason = "FSSAI license is illegible." });
        reject.StatusCode.Should().Be(HttpStatusCode.OK);
        var rejected = await ApiTestHelpers.ReadJsonAsync(reject);
        ApiTestHelpers.GetString(rejected, "verificationStatus").Should().Be("Rejected");
        ApiTestHelpers.GetString(rejected, "rejectionReason").Should().Be("FSSAI license is illegible.");

        // Rejected accounts can still sign in to see the reason and resubmit.
        using var donorClient = _factory.CreateClient();
        var donorLogin = await ApiTestHelpers.LoginAsync(
            donorClient,
            donor.Email,
            ApiFactory.DefaultPassword);
        var donorAccess = ApiTestHelpers.GetString(donorLogin, "accessToken");
        var donorRefresh = ApiTestHelpers.GetString(donorLogin, "refreshToken");

        var toggle = await adminClient.PostAsync(
            $"/api/admin/accounts/{donor.Id}/toggle-active",
            null);
        toggle.StatusCode.Should().Be(HttpStatusCode.OK);
        var toggled = await ApiTestHelpers.ReadJsonAsync(toggle);
        toggled.GetProperty("isActive").GetBoolean().Should().BeFalse();

        var refreshTokens = await _factory.QueryDbAsync(db =>
            db.RefreshTokens.Where(t => t.UserId == donor.Id).ToListAsync());
        refreshTokens.Should().NotBeEmpty();
        refreshTokens.Should().OnlyContain(t => t.RevokedAtUtc != null);

        // A still-valid access token is rejected by the DB-backed active-account check.
        using var donorAuthorized = ApiTestHelpers.CreateAuthorizedClient(_factory, donorAccess);
        var me = await donorAuthorized.GetAsync("/api/auth/me");
        me.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var problem = await ApiTestHelpers.ReadJsonAsync(me);
        problem.GetProperty("code").GetString().Should().Be("ACCOUNT_INACTIVE");

        var refreshAfterDeactivation = await donorClient.PostAsJsonAsync(
            "/api/auth/refresh",
            new { refreshToken = donorRefresh });
        refreshAfterDeactivation.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var loginAfterDeactivation = await donorClient.PostAsJsonAsync("/api/auth/login", new
        {
            email = donor.Email,
            password = ApiFactory.DefaultPassword
        });
        loginAfterDeactivation.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var reactivate = await adminClient.PostAsync(
            $"/api/admin/accounts/{donor.Id}/toggle-active",
            null);
        reactivate.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ApiTestHelpers.ReadJsonAsync(reactivate)).GetProperty("isActive").GetBoolean()
            .Should().BeTrue();

        var loginAfterReactivation = await donorClient.PostAsJsonAsync("/api/auth/login", new
        {
            email = donor.Email,
            password = ApiFactory.DefaultPassword
        });
        loginAfterReactivation.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Reject_WithoutReason_Returns400()
    {
        await _factory.EnsureAdminAsync();
        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Pending);
        using var adminClient = await CreateAdminClientAsync();

        var response = await adminClient.PostAsJsonAsync(
            $"/api/admin/accounts/{donor.Id}/reject",
            new { reason = "" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetAccounts_FiltersByStatusAndRole()
    {
        await _factory.EnsureAdminAsync();
        var pendingDonor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Pending);
        var approvedNgo = await _factory.CreateUserAsync(UserRole.VerifiedNGO, VerificationStatus.Approved);
        using var adminClient = await CreateAdminClientAsync();

        var response = await adminClient.GetAsync(
            "/api/admin/accounts?verificationStatus=Pending&role=FoodDonor");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var accounts = await ApiTestHelpers.ReadJsonAsync(response);
        accounts.ValueKind.Should().Be(JsonValueKind.Array);
        accounts.GetArrayLength().Should().BeGreaterThan(0);

        var emails = accounts.EnumerateArray()
            .Select(a => a.GetProperty("email").GetString())
            .ToList();

        emails.Should().Contain(pendingDonor.Email);
        emails.Should().NotContain(approvedNgo.Email);

        foreach (var account in accounts.EnumerateArray())
        {
            account.GetProperty("role").GetString().Should().Be("FoodDonor");
            account.GetProperty("verificationStatus").GetString().Should().Be("Pending");
        }
    }

    [Fact]
    public async Task GetDocument_StreamsPrivateKycInline()
    {
        await _factory.EnsureAdminAsync();
        var email = $"kyc-view-{Guid.NewGuid():N}@example.test";
        var otp = await ApiTestHelpers.RequestRegisterOtpAsync(_factory, email);
        using var registrationForm = ApiTestHelpers.CreateRegisterForm(
            email,
            nameof(UserRole.FoodDonor),
            emailOtpCode: otp);
        using var anonymous = _factory.CreateClient();
        var registration = await anonymous.PostAsync("/api/auth/register", registrationForm);
        registration.StatusCode.Should().Be(HttpStatusCode.Created);

        var registered = await ApiTestHelpers.ReadJsonAsync(registration);
        var userId = ApiTestHelpers.GetGuid(registered, "id");
        var documentId = ApiTestHelpers.GetGuid(registered.GetProperty("documents")[0], "id");

        using var adminClient = await CreateAdminClientAsync();
        var response = await adminClient.GetAsync(
            $"/api/admin/accounts/{userId}/documents/{documentId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        response.Content.Headers.GetValues("Content-Disposition").Single().Should().StartWith("inline");
        response.Headers.CacheControl!.NoStore.Should().BeTrue();

        var bytes = await response.Content.ReadAsByteArrayAsync();
        bytes.Should().Equal(ApiTestHelpers.ValidPdf());
    }

    [Fact]
    public async Task NonAdmin_CannotAccessAdminEndpoints()
    {
        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var client = _factory.CreateClient();
        var login = await ApiTestHelpers.LoginAsync(client, donor.Email, ApiFactory.DefaultPassword);
        using var authorized = ApiTestHelpers.CreateAuthorizedClient(
            _factory,
            ApiTestHelpers.GetString(login, "accessToken"));

        var response = await authorized.GetAsync("/api/admin/accounts");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private async Task<HttpClient> CreateAdminClientAsync()
    {
        await _factory.EnsureAdminAsync();
        using var anonymous = _factory.CreateClient();
        var login = await ApiTestHelpers.LoginAsync(
            anonymous,
            ApiFactory.AdminEmail,
            ApiFactory.AdminPassword);

        return ApiTestHelpers.CreateAuthorizedClient(
            _factory,
            ApiTestHelpers.GetString(login, "accessToken"));
    }
}
