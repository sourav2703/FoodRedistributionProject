namespace FoodRedistribution.Application.Common.Geo;

/// <summary>Great-circle distance helpers used by the live listing feed.</summary>
public static class GeoDistance
{
    /// <summary>Mean Earth radius in kilometres.</summary>
    public const double EarthRadiusKm = 6371d;

    /// <summary>
    /// Computes the Haversine distance in kilometres between two WGS-84 coordinates.
    /// </summary>
    public static double CalculateKm(double fromLatitude, double fromLongitude, double toLatitude, double toLongitude)
    {
        var lat1 = DegreesToRadians(fromLatitude);
        var lat2 = DegreesToRadians(toLatitude);
        var deltaLat = DegreesToRadians(toLatitude - fromLatitude);
        var deltaLon = DegreesToRadians(toLongitude - fromLongitude);

        var a = Math.Sin(deltaLat / 2) * Math.Sin(deltaLat / 2)
                + Math.Cos(lat1) * Math.Cos(lat2)
                * Math.Sin(deltaLon / 2) * Math.Sin(deltaLon / 2);

        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return EarthRadiusKm * c;
    }

    private static double DegreesToRadians(double degrees) => degrees * Math.PI / 180d;
}
