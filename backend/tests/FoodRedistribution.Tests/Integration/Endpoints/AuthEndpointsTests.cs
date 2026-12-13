using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Tests.Integration.Endpoints;

[Collection(ApiCollection.Name)]
public class AuthEndpointsTests
{
    private readonly ApiFactory _factory;

    public AuthEndpointsTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Register_Donor_CreatesPendingAccountAndStoresKyc()
    {
        var email = UniqueEmail("donor");
        var otp = await ApiTestHelpers.RequestRegisterOtpAsync(_factory, email);
        using var form = ApiTestHelpers.CreateRegisterForm(
            email,
            nameof(UserRole.FoodDonor),
            emailOtpCode: otp);
        using var client = _factory.CreateClient();

        var response = await client.PostAsync("/api/auth/register", form);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ApiTestHelpers.ReadJsonAsync(response);
        ApiTestHelpers.GetString(body, "verificationStatus").Should().Be("Pending");
        ApiTestHelpers.GetString(body, "role").Should().Be("FoodDonor");
        ApiTestHelpers.GetString(body, "email").Should().Be(email);
        body.GetProperty("documents").GetArrayLength().Should().Be(1);

        var userId = ApiTestHelpers.GetGuid(body, "id");
        var storedName = await _factory.QueryDbAsync(async db =>
            (await db.VerificationDocuments.SingleAsync(d => d.UserId == userId)).StoredFileName);

        File.Exists(Path.Combine(_factory.StorageRoot, storedName)).Should().BeTrue();

        var user = await _factory.QueryDbAsync(db => db.Users.SingleAsync(u => u.Id == userId));
        user.IsActive.Should().BeTrue();
        user.VerificationStatus.Should().Be(VerificationStatus.Pending);
        user.PasswordHash.Should().NotContain("Password123");
    }

    [Fact]
    public async Task Register_Ngo_WithCapacity_CreatesPendingAccount()
    {
        var email = UniqueEmail("ngo");
        var otp = await ApiTestHelpers.RequestRegisterOtpAsync(_factory, email);
        using var form = ApiTestHelpers.CreateRegisterForm(
            email,
            nameof(UserRole.VerifiedNGO),
            emailOtpCode: otp);
        using var client = _factory.CreateClient();

        var response = await client.PostAsync("/api/auth/register", form);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ApiTestHelpers.ReadJsonAsync(response);
        ApiTestHelpers.GetString(body, "role").Should().Be("VerifiedNGO");
        body.GetProperty("maxServingCapacity").GetInt32().Should().Be(80);
        ApiTestHelpers.GetString(body, "verificationStatus").Should().Be("Pending");
    }

    [Fact]
    public async Task Register_Ngo_WithoutRequiredFields_Returns400()
    {
        var email = UniqueEmail("ngo-missing");
        var otp = await ApiTestHelpers.RequestRegisterOtpAsync(_factory, email);
        using var form = ApiTestHelpers.CreateRegisterForm(
            email,
            nameof(UserRole.VerifiedNGO),
            includeNgoFields: false,
            emailOtpCode: otp);
        using var client = _factory.CreateClient();

        var response = await client.PostAsync("/api/auth/register", form);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Register_AdminRole_IsRejected()
    {
        var email = UniqueEmail("admin-self");
        using var form = ApiTestHelpers.CreateRegisterForm(email, nameof(UserRole.Admin));
        using var client = _factory.CreateClient();

        var response = await client.PostAsync("/api/auth/register", form);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var userExists = await _factory.QueryDbAsync(db => db.Users.AnyAsync(u => u.Email == email));
        userExists.Should().BeFalse();
    }

    [Fact]
    public async Task Register_FileWithMismatchedMagicBytes_IsRejected()
    {
        var email = UniqueEmail("bad-file");
        var otp = await ApiTestHelpers.RequestRegisterOtpAsync(_factory, email);
        using var form = ApiTestHelpers.CreateRegisterForm(
            email,
            nameof(UserRole.FoodDonor),
            kycBytes: ApiTestHelpers.InvalidPdf(),
            emailOtpCode: otp);
        using var client = _factory.CreateClient();

        var response = await client.PostAsync("/api/auth/register", form);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await ApiTestHelpers.ReadJsonAsync(response);
        problem.GetProperty("code").GetString().Should().Be("INVALID_KYC_FILE");

        var userExists = await _factory.QueryDbAsync(db => db.Users.AnyAsync(u => u.Email == email));
        userExists.Should().BeFalse();
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsTokenPairAndProfile()
    {
        var email = UniqueEmail("login");
        var otp = await ApiTestHelpers.RequestRegisterOtpAsync(_factory, email);
        using (var registrationForm = ApiTestHelpers.CreateRegisterForm(
                   email,
                   nameof(UserRole.FoodDonor),
                   emailOtpCode: otp))
        {
            using var registrationClient = _factory.CreateClient();
            var registration = await registrationClient.PostAsync("/api/auth/register", registrationForm);
            registration.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        using var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email,
            password = ApiFactory.DefaultPassword
        });

        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ApiTestHelpers.ReadJsonAsync(login);
        ApiTestHelpers.GetString(body, "accessToken").Should().NotBeNullOrWhiteSpace();
        ApiTestHelpers.GetString(body, "refreshToken").Should().NotBeNullOrWhiteSpace();
        body.GetProperty("user").GetProperty("email").GetString().Should().Be(email);
        body.GetProperty("user").GetProperty("verificationStatus").GetString().Should().Be("Pending");
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401()
    {
        var user = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = user.Email,
            password = "WrongPassword1"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_DeactivatedAccount_Returns403()
    {
        var user = await _factory.CreateUserAsync(
            UserRole.FoodDonor,
            VerificationStatus.Approved,
            isActive: false);
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = user.Email,
            password = ApiFactory.DefaultPassword
        });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var problem = await ApiTestHelpers.ReadJsonAsync(response);
        problem.GetProperty("code").GetString().Should().Be("ACCOUNT_INACTIVE");
    }

    [Fact]
    public async Task Refresh_RotatesTokenAndRevokesPreviousOne()
    {
        var user = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var client = _factory.CreateClient();
        var login = await ApiTestHelpers.LoginAsync(client, user.Email, ApiFactory.DefaultPassword);
        var originalRefresh = ApiTestHelpers.GetString(login, "refreshToken");

        var refreshResponse = await client.PostAsJsonAsync("/api/auth/refresh", new
        {
            refreshToken = originalRefresh
        });

        refreshResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var refreshed = await ApiTestHelpers.ReadJsonAsync(refreshResponse);
        var rotatedRefresh = ApiTestHelpers.GetString(refreshed, "refreshToken");
        rotatedRefresh.Should().NotBe(originalRefresh);
        ApiTestHelpers.GetString(refreshed, "accessToken").Should().NotBeNullOrWhiteSpace();

        var tokens = await _factory.QueryDbAsync(db =>
            db.RefreshTokens.Where(t => t.UserId == user.Id).ToListAsync());
        tokens.Should().HaveCount(2);
        var revoked = tokens.Single(t => t.RevokedAtUtc is not null);
        revoked.ReplacedByTokenHash.Should().NotBeNullOrWhiteSpace();
        tokens.Single(t => t.RevokedAtUtc is null).TokenHash.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ReusingRotatedRefreshToken_RevokesFamilyAndReturns401()
    {
        var user = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var client = _factory.CreateClient();
        var login = await ApiTestHelpers.LoginAsync(client, user.Email, ApiFactory.DefaultPassword);
        var originalRefresh = ApiTestHelpers.GetString(login, "refreshToken");

        var firstRefresh = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = originalRefresh });
        firstRefresh.StatusCode.Should().Be(HttpStatusCode.OK);
        var refreshed = await ApiTestHelpers.ReadJsonAsync(firstRefresh);
        var rotatedRefresh = ApiTestHelpers.GetString(refreshed, "refreshToken");

        var replay = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = originalRefresh });
        replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var tokens = await _factory.QueryDbAsync(db =>
            db.RefreshTokens.Where(t => t.UserId == user.Id).ToListAsync());
        tokens.Should().OnlyContain(t => t.RevokedAtUtc != null);

        var rotatedStillWorks = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = rotatedRefresh });
        rotatedStillWorks.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_RevokesRefreshToken()
    {
        var user = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var client = _factory.CreateClient();
        var login = await ApiTestHelpers.LoginAsync(client, user.Email, ApiFactory.DefaultPassword);
        var accessToken = ApiTestHelpers.GetString(login, "accessToken");
        var refreshToken = ApiTestHelpers.GetString(login, "refreshToken");

        using var authorized = ApiTestHelpers.CreateAuthorizedClient(_factory, accessToken);
        var logout = await authorized.PostAsJsonAsync("/api/auth/logout", new { refreshToken });
        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var revoked = await _factory.QueryDbAsync(db => db.RefreshTokens
            .Where(t => t.UserId == user.Id)
            .AllAsync(t => t.RevokedAtUtc != null));
        revoked.Should().BeTrue();

        var refreshAfterLogout = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken });
        refreshAfterLogout.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_ReturnsProfileAndKycMetadata()
    {
        var email = UniqueEmail("me");
        var otp = await ApiTestHelpers.RequestRegisterOtpAsync(_factory, email);
        using var registrationForm = ApiTestHelpers.CreateRegisterForm(
            email,
            nameof(UserRole.FoodDonor),
            emailOtpCode: otp);
        using var anonymous = _factory.CreateClient();
        var registration = await anonymous.PostAsync("/api/auth/register", registrationForm);
        registration.StatusCode.Should().Be(HttpStatusCode.Created);

        var login = await ApiTestHelpers.LoginAsync(anonymous, email, ApiFactory.DefaultPassword);
        using var authorized = ApiTestHelpers.CreateAuthorizedClient(
            _factory,
            ApiTestHelpers.GetString(login, "accessToken"));

        var me = await authorized.GetAsync("/api/auth/me");

        me.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ApiTestHelpers.ReadJsonAsync(me);
        ApiTestHelpers.GetString(body, "email").Should().Be(email);
        body.GetProperty("documents").GetArrayLength().Should().Be(1);
        body.GetProperty("documents")[0].GetProperty("originalFileName").GetString()
            .Should().Be("kyc.pdf");
    }

    [Fact]
    public async Task ResubmitDocuments_ForRejectedUser_ResetsToPendingAndReplacesFiles()
    {
        var email = UniqueEmail("resubmit");
        var otp = await ApiTestHelpers.RequestRegisterOtpAsync(_factory, email);
        using var registrationForm = ApiTestHelpers.CreateRegisterForm(
            email,
            nameof(UserRole.FoodDonor),
            emailOtpCode: otp);
        using var client = _factory.CreateClient();
        var registration = await client.PostAsync("/api/auth/register", registrationForm);
        registration.StatusCode.Should().Be(HttpStatusCode.Created);

        var registered = await ApiTestHelpers.ReadJsonAsync(registration);
        var userId = ApiTestHelpers.GetGuid(registered, "id");
        var oldDocumentId = ApiTestHelpers.GetGuid(registered.GetProperty("documents")[0], "id");

        var oldStoredName = await _factory.QueryDbAsync(async db =>
            (await db.VerificationDocuments.SingleAsync(d => d.Id == oldDocumentId)).StoredFileName);

        await _factory.ExecuteDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.Id == userId);
            user.VerificationStatus = VerificationStatus.Rejected;
            user.RejectionReason = "License was unreadable.";
            await db.SaveChangesAsync();
        });

        // Rejected users may still sign in so they can see the reason and resubmit.
        var login = await ApiTestHelpers.LoginAsync(client, email, ApiFactory.DefaultPassword);
        using var authorized = ApiTestHelpers.CreateAuthorizedClient(
            _factory,
            ApiTestHelpers.GetString(login, "accessToken"));

        using var resubmission = new MultipartFormDataContent($"----boundary-{Guid.NewGuid():N}");
        ApiTestHelpers.AddKycFile(
            resubmission,
            ApiTestHelpers.ValidPdf("replacement"),
            "replacement-license.pdf");

        var response = await authorized.PostAsync("/api/auth/resubmit-documents", resubmission);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ApiTestHelpers.ReadJsonAsync(response);
        ApiTestHelpers.GetString(body, "verificationStatus").Should().Be("Pending");
        body.GetProperty("rejectionReason").ValueKind.Should().Be(JsonValueKind.Null);
        body.GetProperty("documents").GetArrayLength().Should().Be(1);

        var newDocumentId = ApiTestHelpers.GetGuid(body.GetProperty("documents")[0], "id");
        newDocumentId.Should().NotBe(oldDocumentId);

        var oldDocumentExists = await _factory.QueryDbAsync(db =>
            db.VerificationDocuments.AnyAsync(d => d.Id == oldDocumentId));
        oldDocumentExists.Should().BeFalse();
        File.Exists(Path.Combine(_factory.StorageRoot, oldStoredName)).Should().BeFalse();

        var user = await _factory.QueryDbAsync(db => db.Users.SingleAsync(u => u.Id == userId));
        user.VerificationStatus.Should().Be(VerificationStatus.Pending);
        user.RejectionReason.Should().BeNull();

        var auditExists = await _factory.QueryDbAsync(db =>
            db.AuditLogs.AnyAsync(a => a.EntityId == userId.ToString() && a.Action == "KycResubmitted"));
        auditExists.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateProfile_UpdatesContactAddressAndNgoCapacity_WritesAudit()
    {
        var ngo = await _factory.CreateUserAsync(
            UserRole.VerifiedNGO,
            VerificationStatus.Approved,
            maxServingCapacity: 50);
        using var client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo.Email);

        var response = await client.PutAsJsonAsync("/api/auth/profile", new
        {
            phoneNumber = "9830001234",
            address = "12 Park Street, Kolkata 700016",
            latitude = 22.5535,
            longitude = 88.3520,
            distributingAgencyName = "Updated Field Agency",
            maxServingCapacity = 75
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ApiTestHelpers.ReadJsonAsync(response);
        ApiTestHelpers.GetString(body, "phoneNumber").Should().Be("9830001234");
        ApiTestHelpers.GetString(body, "address").Should().Be("12 Park Street, Kolkata 700016");
        body.GetProperty("latitude").GetDouble().Should().BeApproximately(22.5535, 0.00001);
        ApiTestHelpers.GetString(body, "distributingAgencyName").Should().Be("Updated Field Agency");
        body.GetProperty("maxServingCapacity").GetInt32().Should().Be(75);

        var auditExists = await _factory.QueryDbAsync(db =>
            db.AuditLogs.AnyAsync(a => a.ActorUserId == ngo.Id && a.Action == "ProfileUpdated"));
        auditExists.Should().BeTrue();

        var invalidCapacity = await client.PutAsJsonAsync("/api/auth/profile", new
        {
            phoneNumber = "9830001234",
            maxServingCapacity = 0
        });
        invalidCapacity.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangePassword_RevokesOtherSessionsButKeepsCurrentRefreshToken()
    {
        var user = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var anonymous = _factory.CreateClient();

        var firstLogin = await ApiTestHelpers.LoginAsync(anonymous, user.Email, ApiFactory.DefaultPassword);
        var secondLogin = await ApiTestHelpers.LoginAsync(anonymous, user.Email, ApiFactory.DefaultPassword);

        var currentRefresh = ApiTestHelpers.GetString(firstLogin, "refreshToken");
        using var authorized = ApiTestHelpers.CreateAuthorizedClient(
            _factory,
            ApiTestHelpers.GetString(firstLogin, "accessToken"));

        var response = await authorized.PostAsJsonAsync("/api/auth/change-password", new
        {
            currentPassword = ApiFactory.DefaultPassword,
            newPassword = "NewPassword456",
            refreshToken = currentRefresh
        });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var tokens = await _factory.QueryDbAsync(db =>
            db.RefreshTokens.Where(t => t.UserId == user.Id).ToListAsync());
        tokens.Should().HaveCount(2);
        tokens.Single(t => t.RevokedAtUtc == null).TokenHash.Should().NotBeNullOrWhiteSpace();

        var oldPasswordLogin = await anonymous.PostAsJsonAsync("/api/auth/login", new
        {
            email = user.Email,
            password = ApiFactory.DefaultPassword
        });
        oldPasswordLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var newPasswordLogin = await anonymous.PostAsJsonAsync("/api/auth/login", new
        {
            email = user.Email,
            password = "NewPassword456"
        });
        newPasswordLogin.StatusCode.Should().Be(HttpStatusCode.OK);

        var auditExists = await _factory.QueryDbAsync(db =>
            db.AuditLogs.AnyAsync(a => a.ActorUserId == user.Id && a.Action == "PasswordChanged"));
        auditExists.Should().BeTrue();
    }

    [Fact]
    public async Task LoginOtp_RequestAndVerify_ReturnsTokensAndPreventsReplay()
    {
        var user = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var client = _factory.CreateClient();

        var request = await client.PostAsJsonAsync("/api/auth/request-login-otp", new { email = user.Email });
        request.StatusCode.Should().Be(HttpStatusCode.OK);

        var requested = await ApiTestHelpers.ReadJsonAsync(request);
        requested.GetProperty("sent").GetBoolean().Should().BeTrue();

        var otp = _factory.Emails.OtpFor(user.Email);
        otp.Should().MatchRegex("^[0-9]{6}$");

        var verify = await client.PostAsJsonAsync("/api/auth/verify-login-otp", new
        {
            email = user.Email,
            otpCode = otp
        });
        verify.StatusCode.Should().Be(HttpStatusCode.OK);
        var session = await ApiTestHelpers.ReadJsonAsync(verify);
        ApiTestHelpers.GetString(session, "accessToken").Should().NotBeNullOrWhiteSpace();
        ApiTestHelpers.GetString(session, "refreshToken").Should().NotBeNullOrWhiteSpace();
        session.GetProperty("user").GetProperty("email").GetString().Should().Be(user.Email);

        var replay = await client.PostAsJsonAsync("/api/auth/verify-login-otp", new
        {
            email = user.Email,
            otpCode = otp
        });
        replay.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ForgotPassword_ResetsWithOtp_AndRevokesExistingSessions()
    {
        var user = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var client = _factory.CreateClient();
        var login = await ApiTestHelpers.LoginAsync(client, user.Email, ApiFactory.DefaultPassword);
        var oldRefresh = ApiTestHelpers.GetString(login, "refreshToken");

        var forgot = await client.PostAsJsonAsync("/api/auth/forgot-password", new { email = user.Email });
        forgot.StatusCode.Should().Be(HttpStatusCode.OK);
        await ApiTestHelpers.ReadJsonAsync(forgot);

        var otp = _factory.Emails.OtpFor(user.Email);
        otp.Should().NotBeNullOrWhiteSpace();

        var reset = await client.PostAsJsonAsync("/api/auth/reset-password", new
        {
            email = user.Email,
            otpCode = otp,
            newPassword = "ResetPassword789"
        });
        reset.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var refreshAfterReset = await client.PostAsJsonAsync("/api/auth/refresh", new
        {
            refreshToken = oldRefresh
        });
        refreshAfterReset.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var loginWithNewPassword = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = user.Email,
            password = "ResetPassword789"
        });
        loginWithNewPassword.StatusCode.Should().Be(HttpStatusCode.OK);

        var auditExists = await _factory.QueryDbAsync(db =>
            db.AuditLogs.AnyAsync(a => a.ActorUserId == user.Id && a.Action == "PasswordReset"));
        auditExists.Should().BeTrue();
    }

    private static string UniqueEmail(string prefix) =>
        $"{prefix}-{Guid.NewGuid():N}@example.test";
}
