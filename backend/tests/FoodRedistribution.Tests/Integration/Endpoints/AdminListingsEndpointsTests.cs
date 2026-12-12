using System.Net;
using System.Text.Json;
using FluentAssertions;
using FoodRedistribution.Domain.Entities;
using FoodRedistribution.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FoodRedistribution.Tests.Integration.Endpoints;

[Collection(ApiCollection.Name)]
public class AdminListingsEndpointsTests
{
    private readonly ApiFactory _factory;

    public AdminListingsEndpointsTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AdminListings_ReturnsNewestFirst_WithDonorAndReservationDetails_AndFilters()
    {
        using var adminClient = await CreateAdminClientAsync();
        var marker = $"admin-listings-{Guid.NewGuid():N}";
        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        var ngo = await _factory.CreateUserAsync(UserRole.VerifiedNGO, VerificationStatus.Approved);
        var now = DateTime.UtcNow;

        await _factory.ExecuteDbAsync(async db =>
        {
            var trackedDonor = await db.Users.SingleAsync(u => u.Id == donor.Id);
            trackedDonor.FullName = $"Donor {marker}";
            var older = new FoodListing
            {
                DonorId = donor.Id,
                Title = $"Cooked batch {marker}",
                Description = "Fresh cooked meals for the admin directory.",
                FoodCategory = FoodCategory.CookedMeals,
                TotalServings = 100,
                RemainingServings = 60,
                StorageCondition = StorageCondition.HotPacked,
                HygieneConfirmed = true,
                PreparedAtUtc = now.AddHours(-2),
                ExpiresAtUtc = now.AddHours(2),
                PickupAddress = $"Salt Lake {marker}, Kolkata",
                Latitude = 22.5867,
                Longitude = 88.4172,
                Status = ListingStatus.PartiallyReserved,
                CreatedAtUtc = now.AddHours(-2)
            };

            var newer = new FoodListing
            {
                DonorId = donor.Id,
                Title = $"Bakery batch {marker}",
                Description = "Bakery surplus for the admin directory.",
                FoodCategory = FoodCategory.Bakery,
                TotalServings = 40,
                RemainingServings = 40,
                StorageCondition = StorageCondition.Ambient,
                HygieneConfirmed = true,
                PreparedAtUtc = now.AddHours(-1),
                ExpiresAtUtc = now.AddHours(1),
                PickupAddress = $"Park Street {marker}, Kolkata",
                Latitude = 22.5535,
                Longitude = 88.3520,
                Status = ListingStatus.Available,
                CreatedAtUtc = now.AddHours(-1)
            };

            db.FoodListings.AddRange(older, newer);
            db.Reservations.Add(new Reservation
            {
                ListingId = older.Id,
                NgoId = ngo.Id,
                ClaimedServings = 40,
                AssignedVolunteerName = "Admin Directory Volunteer",
                PickupOtpCode = "835270",
                Status = ReservationStatus.Reserved,
                ClaimedAtUtc = now.AddMinutes(-20),
                CreatedAtUtc = now.AddMinutes(-20)
            });
            await db.SaveChangesAsync();
        });

        var all = await GetListingsAsync(adminClient, $"?search={marker}");
        all.GetArrayLength().Should().Be(2);
        all[0].GetProperty("title").GetString().Should().Contain("Bakery batch");
        all[1].GetProperty("title").GetString().Should().Contain("Cooked batch");
        all[0].GetProperty("status").GetString().Should().Be("Available");
        all[1].GetProperty("remainingServings").GetInt32().Should().Be(60);
        all[1].GetProperty("totalServings").GetInt32().Should().Be(100);
        all[1].GetProperty("donorName").GetString().Should().Be($"Donor {marker}");
        all[1].GetProperty("reservationCount").GetInt32().Should().Be(1);
        all[1].GetProperty("reservations").GetArrayLength().Should().Be(1);
        all[1].GetProperty("reservations")[0].GetProperty("claimedServings").GetInt32().Should().Be(40);
        all[1].GetProperty("expiresAtUtc").GetString().Should().EndWith("Z");

        var available = await GetListingsAsync(adminClient, $"?search={marker}&status=Available");
        available.GetArrayLength().Should().Be(1);
        available[0].GetProperty("title").GetString().Should().Contain("Bakery batch");

        var bakery = await GetListingsAsync(adminClient, $"?search={marker}&category=Bakery");
        bakery.GetArrayLength().Should().Be(1);
        bakery[0].GetProperty("foodCategory").GetString().Should().Be("Bakery");

        var byDonorName = await GetListingsAsync(adminClient, $"?search=Donor%20{marker}");
        byDonorName.GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task AdminListings_IsForbiddenForNonAdmin()
    {
        var donor = await _factory.CreateUserAsync(UserRole.FoodDonor, VerificationStatus.Approved);
        using var client = await ApiTestHelpers.CreateAuthorizedClientForUserAsync(_factory, donor.Email);

        var response = await client.GetAsync("/api/admin/listings");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private static async Task<JsonElement> GetListingsAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync($"/api/admin/listings{query}");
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
