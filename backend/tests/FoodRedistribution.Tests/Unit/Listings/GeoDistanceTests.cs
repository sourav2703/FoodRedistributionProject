using FluentAssertions;
using FoodRedistribution.Application.Common.Geo;

namespace FoodRedistribution.Tests.Unit.Listings;

public class GeoDistanceTests
{
    [Fact]
    public void SamePoint_ReturnsZero()
    {
        GeoDistance.CalculateKm(22.5726, 88.3639, 22.5726, 88.3639)
            .Should().Be(0d);
    }

    [Fact]
    public void OneDegreeOfLongitudeAtEquator_MatchesExpectedEarthArc()
    {
        GeoDistance.CalculateKm(0d, 0d, 0d, 1d)
            .Should().BeApproximately(111.195, 0.01);
    }

    [Fact]
    public void KolkataLocations_MatchReferenceHaversine()
    {
        // Salt Lake Sector V -> Park Street.
        GeoDistance.CalculateKm(22.5867, 88.4172, 22.5535, 88.3520)
            .Should().BeApproximately(7.645, 0.01);
    }

    [Fact]
    public void Distance_IsSymmetric()
    {
        var forward = GeoDistance.CalculateKm(22.5867, 88.4172, 22.5535, 88.3520);
        var reverse = GeoDistance.CalculateKm(22.5535, 88.3520, 22.5867, 88.4172);

        forward.Should().BeApproximately(reverse, 1e-9);
    }
}
