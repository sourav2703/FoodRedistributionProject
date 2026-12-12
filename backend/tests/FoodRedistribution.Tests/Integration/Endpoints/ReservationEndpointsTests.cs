using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Tests.Integration.Endpoints;

[Collection(ApiCollection.Name)]
public class ReservationEndpointsTests
{
    private readonly ApiFactory _factory;

    public ReservationEndpointsTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SplitClaim_ThreeNgos_ThirdConflicts_AndDonorNeverSeesOtp()
    {
        var (donor, donorClient, listingId) = await CreateDonorListingAsync(200);

        var ngo1 = await CreateNgoAsync(capacity: 150);
        var ngo2 = await CreateNgoAsync(capacity: 150);
        var ngo3 = await CreateNgoAsync(capacity: 150);
        using var ngo1Client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo1.Email);
        using var ngo2Client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo2.Email);
        using var ngo3Client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo3.Email);

        var first = await ClaimAsync(ngo1Client, listingId, 80);
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        var firstReservation = await ApiTestHelpers.ReadJsonAsync(first);
        var otp1 = ApiTestHelpers.GetString(firstReservation, "pickupOtpCode");
        otp1.Should().MatchRegex("^[0-9]{6}$");

        (await GetDonorListingAsync(donorClient, listingId))
            .GetProperty("remainingServings").GetInt32().Should().Be(120);
        (await GetDonorListingAsync(donorClient, listingId))
            .GetProperty("status").GetString().Should().Be("PartiallyReserved");

        var duplicate = await ClaimAsync(ngo1Client, listingId, 1);
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        ApiTestHelpers.GetString(await ApiTestHelpers.ReadJsonAsync(duplicate), "code")
            .Should().Be("DUPLICATE_ACTIVE_CLAIM");

        var second = await ClaimAsync(ngo2Client, listingId, 120);
        second.StatusCode.Should().Be(HttpStatusCode.OK);

        var donorListing = await GetDonorListingAsync(donorClient, listingId);
        donorListing.GetProperty("remainingServings").GetInt32().Should().Be(0);
        donorListing.GetProperty("status").GetString().Should().Be("Reserved");

        var reservations = donorListing.GetProperty("reservations");
        reservations.GetArrayLength().Should().Be(2);

        foreach (var reservation in reservations.EnumerateArray())
        {
            reservation.TryGetProperty("pickupOtpCode", out _).Should().BeFalse();

            reservation.TryGetProperty("ngoName", out _).Should().BeTrue();
            reservation.TryGetProperty("distributingAgencyName", out _).Should().BeTrue();
            reservation.GetProperty("claimedServings").GetInt32().Should().BePositive();
            reservation.TryGetProperty("assignedVolunteerName", out _).Should().BeTrue();
            reservation.TryGetProperty("freshnessVerified", out _).Should().BeTrue();
            reservation.TryGetProperty("qualityRemarks", out _).Should().BeTrue();
        }

        var third = await ClaimAsync(ngo3Client, listingId, 1);
        third.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // The NGO view is the only place the OTP is exposed.
        var mine = await ngo1Client.GetAsync("/api/reservations/mine");
        mine.StatusCode.Should().Be(HttpStatusCode.OK);
        var mineReservation = (await ApiTestHelpers.ReadJsonAsync(mine))
            .EnumerateArray()
            .Single(r => r.GetProperty("id").GetGuid() == firstReservation.GetProperty("id").GetGuid());

        mineReservation.GetProperty("pickupOtpCode").GetString().Should().Be(otp1);
        mineReservation.GetProperty("listingExpiresAtUtc").ValueKind.Should().NotBe(JsonValueKind.Null);
        mineReservation.GetProperty("donorName").GetString().Should().Be(donor.FullName);
        mineReservation.GetProperty("donorPhoneNumber").GetString().Should().Be(donor.PhoneNumber);
        mineReservation.GetProperty("pickupAddress").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Claim_OverCapacity_Returns409WithProblemCode()
    {
        var (_, _, listingId) = await CreateDonorListingAsync(100);
        var ngo = await CreateNgoAsync(capacity: 30);
        using var ngoClient = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo.Email);

        var response = await ClaimAsync(ngoClient, listingId, 40);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        ApiTestHelpers.GetString(await ApiTestHelpers.ReadJsonAsync(response), "code")
            .Should().Be("LISTING_OVER_CAPACITY");
    }

    [Fact]
    public async Task Claim_PendingNgo_IsForbidden()
    {
        var (_, _, listingId) = await CreateDonorListingAsync(50);
        var ngo = await _factory.CreateUserAsync(UserRole.VerifiedNGO, VerificationStatus.Pending);
        using var ngoClient = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo.Email);

        var response = await ClaimAsync(ngoClient, listingId, 5);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        ApiTestHelpers.GetString(await ApiTestHelpers.ReadJsonAsync(response), "code")
            .Should().Be("ACCOUNT_PENDING");
    }

    [Fact]
    public async Task Claim_ExpiredListing_Returns409()
    {
        var (_, _, listingId) = await CreateDonorListingAsync(50);
        await ExpireListingAsync(listingId);

        var ngo = await CreateNgoAsync(capacity: 100);
        using var ngoClient = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo.Email);

        var response = await ClaimAsync(ngoClient, listingId, 5);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        ApiTestHelpers.GetString(await ApiTestHelpers.ReadJsonAsync(response), "code")
            .Should().Be("LISTING_EXPIRED");
    }

    [Fact]
    public async Task Handover_InvalidOtpIsRejected_ThenValidOtpCompletesListing()
    {
        var (donor, donorClient, listingId) = await CreateDonorListingAsync(40);
        var ngo = await CreateNgoAsync(capacity: 100);
        using var ngoClient = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo.Email);

        var claim = await ClaimAsync(ngoClient, listingId, 40);
        claim.StatusCode.Should().Be(HttpStatusCode.OK);
        var reservation = await ApiTestHelpers.ReadJsonAsync(claim);
        var reservationId = ApiTestHelpers.GetGuid(reservation, "id");
        var otp = ApiTestHelpers.GetString(reservation, "pickupOtpCode");

        // Generated OTPs are always >= 100000, so this cannot collide.
        var wrongOtp = await donorClient.PostAsJsonAsync(
            $"/api/reservations/{reservationId}/verify-handover",
            new { otpCode = "000000", freshnessVerified = true, qualityRemarks = (string?)null });
        wrongOtp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        ApiTestHelpers.GetString(await ApiTestHelpers.ReadJsonAsync(wrongOtp), "code")
            .Should().Be("INVALID_OTP");

        var handover = await donorClient.PostAsJsonAsync(
            $"/api/reservations/{reservationId}/verify-handover",
            new { otpCode = otp, freshnessVerified = true, qualityRemarks = "Fresh on arrival." });
        handover.StatusCode.Should().Be(HttpStatusCode.OK);

        var completed = await ApiTestHelpers.ReadJsonAsync(handover);
        ApiTestHelpers.GetString(completed, "status").Should().Be("PickedUp");
        completed.GetProperty("freshnessVerified").GetBoolean().Should().BeTrue();

        var listing = await GetDonorListingAsync(donorClient, listingId);
        listing.GetProperty("status").GetString().Should().Be("Completed");
        listing.GetProperty("remainingServings").GetInt32().Should().Be(0);

        var reservationStatus = await _factory.QueryDbAsync(db =>
            db.Reservations.Where(r => r.Id == reservationId)
                .Select(r => r.Status)
                .SingleAsync());
        reservationStatus.Should().Be(ReservationStatus.PickedUp);

        var auditExists = await _factory.QueryDbAsync(db =>
            db.AuditLogs.AnyAsync(a => a.Action == "ReservationPickedUp" && a.EntityId == reservationId.ToString()));
        auditExists.Should().BeTrue();

        _ = donor;
    }

    [Fact]
    public async Task Handover_StaleFood_ReducesHygieneScore_AndLogsQualityAlert()
    {
        var (donor, donorClient, listingId) = await CreateDonorListingAsync(20);
        var ngo = await CreateNgoAsync(capacity: 100);
        using var ngoClient = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo.Email);

        var claim = await ClaimAsync(ngoClient, listingId, 20);
        var reservationId = ApiTestHelpers.GetGuid(await ApiTestHelpers.ReadJsonAsync(claim), "id");
        var otp = ApiTestHelpers.GetString(await ApiTestHelpers.ReadJsonAsync(claim), "pickupOtpCode");

        var handover = await donorClient.PostAsJsonAsync(
            $"/api/reservations/{reservationId}/verify-handover",
            new
            {
                otpCode = otp,
                freshnessVerified = false,
                qualityRemarks = "Food smelled spoiled at pickup."
            });

        handover.StatusCode.Should().Be(HttpStatusCode.OK);
        var rejected = await ApiTestHelpers.ReadJsonAsync(handover);
        ApiTestHelpers.GetString(rejected, "status").Should().Be("RejectedStale");
        rejected.GetProperty("freshnessVerified").GetBoolean().Should().BeFalse();

        var hygieneScore = await _factory.QueryDbAsync(db =>
            db.Users.Where(u => u.Id == donor.Id).Select(u => u.HygieneScore).SingleAsync());
        hygieneScore.Should().Be(99.5m);

        var alertExists = await _factory.QueryDbAsync(db =>
            db.AuditLogs.AnyAsync(a => a.Action == "QualityAlert" && a.EntityId == reservationId.ToString()));
        alertExists.Should().BeTrue();
    }

    [Fact]
    public async Task Handover_StaleWithoutRemarks_ReturnsValidationProblem()
    {
        var (_, donorClient, listingId) = await CreateDonorListingAsync(20);
        var ngo = await CreateNgoAsync(capacity: 100);
        using var ngoClient = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo.Email);

        var claimResponse = await ClaimAsync(ngoClient, listingId, 20);
        var reservation = await ApiTestHelpers.ReadJsonAsync(claimResponse);
        var reservationId = ApiTestHelpers.GetGuid(reservation, "id");
        var otp = ApiTestHelpers.GetString(reservation, "pickupOtpCode");

        var handover = await donorClient.PostAsJsonAsync(
            $"/api/reservations/{reservationId}/verify-handover",
            new { otpCode = otp, freshnessVerified = false, qualityRemarks = "" });

        handover.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Cancel_Unexpired_RestoresServingsAndRecomputesStatus()
    {
        var (_, donorClient, listingId) = await CreateDonorListingAsync(100);

        var ngo1 = await CreateNgoAsync(capacity: 100);
        var ngo2 = await CreateNgoAsync(capacity: 100);
        using var ngo1Client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo1.Email);
        using var ngo2Client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo2.Email);

        var claim1 = await ClaimAsync(ngo1Client, listingId, 60);
        var claim2 = await ClaimAsync(ngo2Client, listingId, 20);
        var reservation2Id = ApiTestHelpers.GetGuid(await ApiTestHelpers.ReadJsonAsync(claim2), "id");

        var listingAfterClaims = await GetDonorListingAsync(donorClient, listingId);
        listingAfterClaims.GetProperty("remainingServings").GetInt32().Should().Be(20);
        listingAfterClaims.GetProperty("status").GetString().Should().Be("PartiallyReserved");

        var cancelOne = await ngo2Client.PostAsync($"/api/reservations/{reservation2Id}/cancel", null);
        cancelOne.StatusCode.Should().Be(HttpStatusCode.OK);

        var listingAfterFirstCancel = await GetDonorListingAsync(donorClient, listingId);
        listingAfterFirstCancel.GetProperty("remainingServings").GetInt32().Should().Be(40);
        listingAfterFirstCancel.GetProperty("status").GetString().Should().Be("PartiallyReserved");

        var reservation1Id = ApiTestHelpers.GetGuid(await ApiTestHelpers.ReadJsonAsync(claim1), "id");
        var cancelTwo = await ngo1Client.PostAsync($"/api/reservations/{reservation1Id}/cancel", null);
        cancelTwo.StatusCode.Should().Be(HttpStatusCode.OK);

        var listingAfterSecondCancel = await GetDonorListingAsync(donorClient, listingId);
        listingAfterSecondCancel.GetProperty("remainingServings").GetInt32().Should().Be(100);
        listingAfterSecondCancel.GetProperty("status").GetString().Should().Be("Available");

        var cancelledCount = await _factory.QueryDbAsync(db =>
            db.Reservations.CountAsync(r =>
                r.ListingId == listingId && r.Status == ReservationStatus.Cancelled));
        cancelledCount.Should().Be(2);
    }

    [Fact]
    public async Task Cancel_AfterExpiry_MarksListingExpiredWithoutRestoringServings()
    {
        var (_, donorClient, listingId) = await CreateDonorListingAsync(50);
        var ngo = await CreateNgoAsync(capacity: 100);
        using var ngoClient = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, ngo.Email);

        var claim = await ClaimAsync(ngoClient, listingId, 20);
        var reservationId = ApiTestHelpers.GetGuid(await ApiTestHelpers.ReadJsonAsync(claim), "id");

        (await GetDonorListingAsync(donorClient, listingId))
            .GetProperty("remainingServings").GetInt32().Should().Be(30);

        await ExpireListingAsync(listingId);

        var cancel = await ngoClient.PostAsync($"/api/reservations/{reservationId}/cancel", null);
        cancel.StatusCode.Should().Be(HttpStatusCode.OK);

        var listing = await GetDonorListingAsync(donorClient, listingId);
        listing.GetProperty("status").GetString().Should().Be("Expired");
        listing.GetProperty("remainingServings").GetInt32().Should().Be(30);
    }

    private async Task<(User Donor, HttpClient Client, Guid ListingId)> CreateDonorListingAsync(int servings)
    {
        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        var client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, donor.Email);

        var response = await client.PostAsJsonAsync(
            "/api/listings",
            ApiTestHelpers.BuildListingPayload(totalServings: servings));
        response.EnsureSuccessStatusCode();

        var listingId = ApiTestHelpers.GetGuid(await ApiTestHelpers.ReadJsonAsync(response), "id");
        return (donor, client, listingId);
    }

    private async Task<User> CreateNgoAsync(int capacity)
    {
        return await _factory.CreateUserAsync(
            UserRole.VerifiedNGO,
            VerificationStatus.Approved,
            maxServingCapacity: capacity,
            latitude: 22.5726,
            longitude: 88.3639);
    }

    private static Task<HttpResponseMessage> ClaimAsync(HttpClient client, Guid listingId, int servings) =>
        client.PostAsJsonAsync(
            $"/api/listings/{listingId}/claim",
            new { requestedServings = servings, assignedVolunteerName = "Volunteer One" });

    private async Task<JsonElement> GetDonorListingAsync(HttpClient donorClient, Guid listingId)
    {
        var response = await donorClient.GetAsync("/api/listings/mine");
        response.EnsureSuccessStatusCode();

        var listings = await ApiTestHelpers.ReadJsonAsync(response);
        return listings.EnumerateArray()
            .Single(e => e.GetProperty("id").GetGuid() == listingId)
            .Clone();
    }

    private Task ExpireListingAsync(Guid listingId) =>
        _factory.ExecuteDbAsync(async db =>
        {
            var listing = await db.FoodListings.SingleAsync(l => l.Id == listingId);
            listing.ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        });
}
