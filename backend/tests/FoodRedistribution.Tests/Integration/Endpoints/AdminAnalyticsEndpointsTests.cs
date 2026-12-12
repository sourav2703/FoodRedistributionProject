using System.Net;
using System.Text.Json;
using FluentAssertions;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Tests.Integration.Endpoints;

[Collection(ApiCollection.Name)]
public class AdminAnalyticsEndpointsTests
{
    private readonly ApiFactory _factory;

    public AdminAnalyticsEndpointsTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Analytics_ComputesAccurateAggregatesAndBreakdowns()
    {
        using var adminClient = await CreateAdminClientAsync();
        var baseline = await GetAnalyticsAsync(adminClient);

        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        var ngo = await _factory.CreateUserAsync(UserRole.VerifiedNGO, VerificationStatus.Approved);
        var now = DateTime.UtcNow;

        var available = NewListing(donor.Id, FoodCategory.CookedMeals, ListingStatus.Available, 100, 100, now);
        var partial = NewListing(donor.Id, FoodCategory.CookedMeals, ListingStatus.PartiallyReserved, 100, 40, now);
        var expired = NewListing(donor.Id, FoodCategory.Bakery, ListingStatus.Expired, 50, 50, now);

        await _factory.ExecuteDbAsync(async db =>
        {
            db.FoodListings.AddRange(available, partial, expired);
            db.Reservations.AddRange(
                new Reservation
                {
                    ListingId = partial.Id,
                    NgoId = ngo.Id,
                    ClaimedServings = 60,
                    AssignedVolunteerName = "Analytics Volunteer",
                    PickupOtpCode = "123456",
                    Status = ReservationStatus.PickedUp,
                    FreshnessVerified = true,
                    ClaimedAtUtc = now.AddMinutes(-30),
                    CompletedAtUtc = now.AddMinutes(-10),
                    CreatedAtUtc = now.AddMinutes(-30)
                },
                new Reservation
                {
                    ListingId = expired.Id,
                    NgoId = ngo.Id,
                    ClaimedServings = 10,
                    AssignedVolunteerName = "Analytics Volunteer",
                    PickupOtpCode = "654321",
                    Status = ReservationStatus.RejectedStale,
                    FreshnessVerified = false,
                    QualityRemarks = "Cold on arrival.",
                    ClaimedAtUtc = now.AddMinutes(-60),
                    CompletedAtUtc = now.AddMinutes(-50),
                    CreatedAtUtc = now.AddMinutes(-60)
                });
            await db.SaveChangesAsync();
        });

        var after = await GetAnalyticsAsync(adminClient);

        after.GetProperty("totalListings").GetInt32()
            .Should().Be(baseline.GetProperty("totalListings").GetInt32() + 3);
        after.GetProperty("activeListings").GetInt32()
            .Should().Be(baseline.GetProperty("activeListings").GetInt32() + 2);
        after.GetProperty("totalServingsPosted").GetInt32()
            .Should().Be(baseline.GetProperty("totalServingsPosted").GetInt32() + 250);
        after.GetProperty("totalServingsRescued").GetInt32()
            .Should().Be(baseline.GetProperty("totalServingsRescued").GetInt32() + 60);
        after.GetProperty("totalServingsExpired").GetInt32()
            .Should().Be(baseline.GetProperty("totalServingsExpired").GetInt32() + 50);
        after.GetProperty("staleQualityFlagsCount").GetInt32()
            .Should().Be(baseline.GetProperty("staleQualityFlagsCount").GetInt32() + 1);
        after.GetProperty("approvedDonors").GetInt32()
            .Should().Be(baseline.GetProperty("approvedDonors").GetInt32() + 1);
        after.GetProperty("approvedNgos").GetInt32()
            .Should().Be(baseline.GetProperty("approvedNgos").GetInt32() + 1);

        var expectedRate = Math.Round(
            (after.GetProperty("totalServingsRescued").GetInt32() * 100d)
            / after.GetProperty("totalServingsPosted").GetInt32(),
            2,
            MidpointRounding.AwayFromZero);

        after.GetProperty("wasteMitigationRatePercent").GetDouble()
            .Should().BeApproximately(expectedRate, 0.001);

        var cookedMeals = FindCategory(after, "CookedMeals");
        cookedMeals.GetProperty("servingsPosted").GetInt32()
            .Should().Be(CategoryValue(baseline, "CookedMeals", "servingsPosted") + 200);
        cookedMeals.GetProperty("servingsRescued").GetInt32()
            .Should().Be(CategoryValue(baseline, "CookedMeals", "servingsRescued") + 60);

        var bakery = FindCategory(after, "Bakery");
        bakery.GetProperty("servingsExpired").GetInt32()
            .Should().Be(CategoryValue(baseline, "Bakery", "servingsExpired") + 50);

        FindStatus(after, "Available").Should().Be(FindStatus(baseline, "Available") + 1);
        FindStatus(after, "PartiallyReserved").Should().Be(FindStatus(baseline, "PartiallyReserved") + 1);
        FindStatus(after, "Expired").Should().Be(FindStatus(baseline, "Expired") + 1);
    }

    [Fact]
    public async Task Analytics_IsForbiddenForNonAdmin()
    {
        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, donor.Email);

        var response = await client.GetAsync("/api/admin/analytics");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AuditLogs_ArePagedNewestFirstAndFilterable()
    {
        using var adminClient = await CreateAdminClientAsync();
        var marker = Guid.NewGuid().ToString("N");
        var action = $"Sprint4Audit{marker}";
        var entityType = $"Sprint4Entity{marker}";
        var now = DateTime.UtcNow;

        await _factory.ExecuteDbAsync(async db =>
        {
            for (var i = 0; i < 35; i++)
            {
                db.AuditLogs.Add(new AuditLog
                {
                    ActorUserId = null,
                    ActorRole = "Admin",
                    Action = action,
                    EntityType = entityType,
                    EntityId = i.ToString(),
                    DetailsJson = $"{{\"marker\":\"{marker}\"}}",
                    IpAddress = "127.0.0.1",
                    CreatedAtUtc = now.AddMinutes(-i)
                });
            }

            await db.SaveChangesAsync();
        });

        var page1 = await GetAuditLogsAsync(
            adminClient,
            $"?action={action}&page=1&pageSize=10");

        page1.GetProperty("totalCount").GetInt32().Should().Be(35);
        page1.GetProperty("page").GetInt32().Should().Be(1);
        page1.GetProperty("pageSize").GetInt32().Should().Be(10);
        page1.GetProperty("items").GetArrayLength().Should().Be(10);

        var page1Items = page1.GetProperty("items").EnumerateArray().ToList();
        page1Items.Should().OnlyContain(i => i.GetProperty("action").GetString() == action);
        page1Items.Select(i => i.GetProperty("createdAtUtc").GetDateTime())
            .Should().BeInDescendingOrder();
        page1Items[0].GetProperty("entityId").GetString().Should().Be("0");

        var page4 = await GetAuditLogsAsync(
            adminClient,
            $"?action={action}&page=4&pageSize=10");

        page4.GetProperty("totalCount").GetInt32().Should().Be(35);
        page4.GetProperty("items").GetArrayLength().Should().Be(5);
        page4.GetProperty("items")[0].GetProperty("entityId").GetString().Should().Be("30");

        var search = await GetAuditLogsAsync(
            adminClient,
            $"?entityType={entityType}&search={marker}&page=1&pageSize=100");

        search.GetProperty("totalCount").GetInt32().Should().Be(35);
        search.GetProperty("items").GetArrayLength().Should().Be(35);

        var clamped = await GetAuditLogsAsync(adminClient, $"?action={action}&pageSize=500");
        clamped.GetProperty("pageSize").GetInt32().Should().Be(100);

        var noMatch = await GetAuditLogsAsync(adminClient, $"?action={action}&search=no-such-entry");
        noMatch.GetProperty("totalCount").GetInt32().Should().Be(0);
        noMatch.GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task AuditLogs_AreForbiddenForNonAdmin()
    {
        var ngo = await _factory.CreateUserAsync(UserRole.VerifiedNGO, VerificationStatus.Approved);
        using var client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo.Email);

        var response = await client.GetAsync("/api/admin/audit-logs");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private static FoodListing NewListing(
        Guid donorId,
        FoodCategory category,
        ListingStatus status,
        int totalServings,
        int remainingServings,
        DateTime now) => new()
    {
        DonorId = donorId,
        Title = $"Analytics {category} {Guid.NewGuid():N}",
        Description = "Analytics fixture listing.",
        FoodCategory = category,
        TotalServings = totalServings,
        RemainingServings = remainingServings,
        StorageCondition = StorageCondition.HotPacked,
        HygieneConfirmed = true,
        PreparedAtUtc = now.AddHours(-1),
        ExpiresAtUtc = status == ListingStatus.Expired ? now.AddHours(-1) : now.AddHours(3),
        PickupAddress = "Salt Lake Sector V, Kolkata",
        Latitude = 22.5867,
        Longitude = 88.4172,
        Status = status,
        CreatedAtUtc = now.AddHours(-1)
    };

    private static JsonElement FindCategory(JsonElement analytics, string category) =>
        analytics.GetProperty("byCategory").EnumerateArray()
            .Single(c => c.GetProperty("category").GetString() == category);

    private static int CategoryValue(JsonElement analytics, string category, string property) =>
        analytics.GetProperty("byCategory").EnumerateArray()
            .Where(c => c.GetProperty("category").GetString() == category)
            .Select(c => c.GetProperty(property).GetInt32())
            .DefaultIfEmpty(0)
            .Single();

    private static int FindStatus(JsonElement analytics, string status) =>
        analytics.GetProperty("byListingStatus").EnumerateArray()
            .Where(s => s.GetProperty("status").GetString() == status)
            .Select(s => s.GetProperty("count").GetInt32())
            .DefaultIfEmpty(0)
            .Single();

    private static async Task<JsonElement> GetAnalyticsAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/admin/analytics");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await ApiTestHelpers.ReadJsonAsync(response);
    }

    private static async Task<JsonElement> GetAuditLogsAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync($"/api/admin/audit-logs{query}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await ApiTestHelpers.ReadJsonAsync(response);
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
