using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using FoodRedistribution.Application.Common.Geo;
using FoodRedistribution.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Tests.Integration.Endpoints;

[Collection(ApiCollection.Name)]
public class ListingEndpointsTests
{
    private readonly ApiFactory _factory;

    public ListingEndpointsTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CreateListing_ApprovedDonor_ReturnsCreatedAndPersistsListing()
    {
        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, donor.Email);

        var response = await client.PostAsJsonAsync(
            "/api/listings",
            ApiTestHelpers.BuildListingPayload(totalServings: 50));

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var listing = await ApiTestHelpers.ReadJsonAsync(response);
        var listingId = ApiTestHelpers.GetGuid(listing, "id");

        ApiTestHelpers.GetString(listing, "status").Should().Be("Available");
        listing.GetProperty("totalServings").GetInt32().Should().Be(50);
        listing.GetProperty("remainingServings").GetInt32().Should().Be(50);
        ApiTestHelpers.GetString(listing, "foodCategory").Should().Be("CookedMeals");

        var persisted = await _factory.QueryDbAsync(db =>
            db.FoodListings.SingleAsync(l => l.Id == listingId));

        persisted.DonorId.Should().Be(donor.Id);
        persisted.RemainingServings.Should().Be(50);
        persisted.Status.Should().Be(ListingStatus.Available);

        var auditExists = await _factory.QueryDbAsync(db =>
            db.AuditLogs.AnyAsync(a => a.Action == "ListingCreated" && a.EntityId == listingId.ToString()));
        auditExists.Should().BeTrue();
    }

    [Fact]
    public async Task CreateListing_PendingDonor_IsForbidden()
    {
        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Pending);
        using var client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, donor.Email);

        var response = await client.PostAsJsonAsync(
            "/api/listings",
            ApiTestHelpers.BuildListingPayload());

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var problem = await ApiTestHelpers.ReadJsonAsync(response);
        ApiTestHelpers.GetString(problem, "code").Should().Be("ACCOUNT_PENDING");
    }

    [Fact]
    public async Task CreateListing_InactiveDonor_IsForbidden()
    {
        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, donor.Email);

        await _factory.ExecuteDbAsync(async db =>
        {
            var tracked = await db.Users.SingleAsync(u => u.Id == donor.Id);
            tracked.IsActive = false;
            await db.SaveChangesAsync();
        });

        var response = await client.PostAsJsonAsync(
            "/api/listings",
            ApiTestHelpers.BuildListingPayload());

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var problem = await ApiTestHelpers.ReadJsonAsync(response);
        ApiTestHelpers.GetString(problem, "code").Should().Be("ACCOUNT_INACTIVE");
    }

    [Fact]
    public async Task CreateListing_InvalidHygieneOrExpiry_ReturnsValidationProblem()
    {
        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, donor.Email);

        var noHygiene = await client.PostAsJsonAsync(
            "/api/listings",
            ApiTestHelpers.BuildListingPayload(hygieneConfirmed: false));
        noHygiene.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var pastExpiry = await client.PostAsJsonAsync(
            "/api/listings",
            ApiTestHelpers.BuildListingPayload(
                preparedAtUtc: DateTime.UtcNow.AddHours(-5),
                expiresAtUtc: DateTime.UtcNow.AddHours(-1)));
        pastExpiry.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var shelfLifeTooLong = await client.PostAsJsonAsync(
            "/api/listings",
            ApiTestHelpers.BuildListingPayload(
                preparedAtUtc: DateTime.UtcNow,
                expiresAtUtc: DateTime.UtcNow.AddHours(13)));
        shelfLifeTooLong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task LiveFeed_ComputesDistanceFromSavedCoordinates_AndSupportsOverrides()
    {
        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var donorClient = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, donor.Email);

        var createResponse = await donorClient.PostAsJsonAsync(
            "/api/listings",
            ApiTestHelpers.BuildListingPayload(
                foodCategory: "CookedMeals",
                latitude: 22.5867,
                longitude: 88.4172));
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var listingId = ApiTestHelpers.GetGuid(await ApiTestHelpers.ReadJsonAsync(createResponse), "id");

        var ngo = await _factory.CreateUserAsync(
            UserRole.VerifiedNGO,
            VerificationStatus.Approved,
            latitude: 22.5535,
            longitude: 88.3520);
        using var ngoClient = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo.Email);

        var live = await ngoClient.GetAsync("/api/listings/live?category=CookedMeals&sortBy=nearest");
        live.StatusCode.Should().Be(HttpStatusCode.OK);

        var item = FindListing(await ApiTestHelpers.ReadJsonAsync(live), listingId);
        var expected = Math.Round(
            GeoDistance.CalculateKm(22.5535, 88.3520, 22.5867, 88.4172),
            2);

        item.GetProperty("distanceKm").GetDouble().Should().BeApproximately(expected, 0.02);

        var overridden = await ngoClient.GetAsync("/api/listings/live?lat=22.5867&lng=88.4172");
        overridden.StatusCode.Should().Be(HttpStatusCode.OK);
        FindListing(await ApiTestHelpers.ReadJsonAsync(overridden), listingId)
            .GetProperty("distanceKm").GetDouble().Should().BeApproximately(0d, 0.001);

        var expiring = await ngoClient.GetAsync("/api/listings/live?sortBy=expiringSoonest");
        expiring.StatusCode.Should().Be(HttpStatusCode.OK);
        var expiries = (await ApiTestHelpers.ReadJsonAsync(expiring))
            .EnumerateArray()
            .Select(e => e.GetProperty("expiresAtUtc").GetDateTime())
            .ToList();
        expiries.Should().BeInAscendingOrder();

        var invalidSort = await ngoClient.GetAsync("/api/listings/live?sortBy=bogus");
        invalidSort.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        ApiTestHelpers.GetString(await ApiTestHelpers.ReadJsonAsync(invalidSort), "code")
            .Should().Be("INVALID_SORT");
    }

    [Fact]
    public async Task LiveFeed_PendingNgo_IsForbidden()
    {
        var ngo = await _factory.CreateUserAsync(UserRole.VerifiedNGO, VerificationStatus.Pending);
        using var client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo.Email);

        var response = await client.GetAsync("/api/listings/live");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        ApiTestHelpers.GetString(await ApiTestHelpers.ReadJsonAsync(response), "code")
            .Should().Be("ACCOUNT_PENDING");
    }

    [Fact]
    public async Task Cancel_UnclaimedBatch_MarksExpiredAndWritesAudit()
    {
        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, donor.Email);

        var created = await client.PostAsJsonAsync(
            "/api/listings",
            ApiTestHelpers.BuildListingPayload(totalServings: 40));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var listingId = ApiTestHelpers.GetGuid(await ApiTestHelpers.ReadJsonAsync(created), "id");

        var response = await client.PostAsync($"/api/listings/{listingId}/cancel", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ApiTestHelpers.ReadJsonAsync(response);
        ApiTestHelpers.GetString(body, "status").Should().Be("Expired");

        var persisted = await _factory.QueryDbAsync(db =>
            db.FoodListings.SingleAsync(l => l.Id == listingId));
        persisted.Status.Should().Be(ListingStatus.Expired);
        persisted.RemainingServings.Should().Be(40);

        var auditExists = await _factory.QueryDbAsync(db =>
            db.AuditLogs.AnyAsync(a =>
                a.Action == "ListingCancelled" && a.EntityId == listingId.ToString()));
        auditExists.Should().BeTrue();
    }

    [Fact]
    public async Task Cancel_ClaimedBatch_IsRejected()
    {
        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var donorClient = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, donor.Email);

        var created = await donorClient.PostAsJsonAsync(
            "/api/listings",
            ApiTestHelpers.BuildListingPayload(totalServings: 40));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var listingId = ApiTestHelpers.GetGuid(await ApiTestHelpers.ReadJsonAsync(created), "id");

        var ngo = await _factory.CreateUserAsync(
            UserRole.VerifiedNGO,
            VerificationStatus.Approved,
            maxServingCapacity: 20);
        using var ngoClient = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo.Email);

        var claim = await ngoClient.PostAsJsonAsync(
            $"/api/listings/{listingId}/claim",
            new { requestedServings = 10, assignedVolunteerName = "Volunteer One" });
        claim.StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await donorClient.PostAsync($"/api/listings/{listingId}/cancel", null);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var problem = await ApiTestHelpers.ReadJsonAsync(response);
        ApiTestHelpers.GetString(problem, "code").Should().Be("LISTING_NOT_CANCELLABLE");
    }

    private static JsonElement FindListing(JsonElement listings, Guid id) =>
        listings.EnumerateArray().Single(e => e.GetProperty("id").GetGuid() == id);
}
