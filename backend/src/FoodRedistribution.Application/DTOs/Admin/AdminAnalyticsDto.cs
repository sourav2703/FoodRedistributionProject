using FoodRedistribution.Domain.Enums;

namespace FoodRedistribution.Application.DTOs.Admin;

/// <summary>Chart.js-ready dashboard metrics for the admin waste-analytics screen.</summary>
public sealed record AdminAnalyticsDto(
    int TotalListings,
    int ActiveListings,
    int TotalServingsPosted,
    int TotalServingsRescued,
    int TotalServingsExpired,
    double WasteMitigationRatePercent,
    int StaleQualityFlagsCount,
    int ApprovedDonors,
    int ApprovedNgos,
    int PendingKycCount,
    int DeactivatedAccountsCount,
    IReadOnlyList<CategoryAnalyticsDto> ByCategory,
    IReadOnlyList<ListingStatusCountDto> ByListingStatus,
    double FoodSavedKg,
    double Co2PreventedKg);

/// <summary>Per-category servings split used by the analytics bar/doughnut charts.</summary>
public sealed record CategoryAnalyticsDto(
    FoodCategory Category,
    int ServingsPosted,
    int ServingsRescued,
    int ServingsExpired);

/// <summary>Listing count per lifecycle status.</summary>
public sealed record ListingStatusCountDto(
    ListingStatus Status,
    int Count);
