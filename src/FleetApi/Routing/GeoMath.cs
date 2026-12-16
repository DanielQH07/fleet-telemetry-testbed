namespace FleetApi.Routing;

public static class GeoMath
{
    public const double EarthRadiusM = 6_371_008.8;

    /// <summary>
    /// Great-circle ("as the crow flies") distance in metres. No road between two
    /// points can be shorter than this, which is what makes it a safe A* heuristic.
    /// </summary>
    public static double HaversineM(double lat1, double lon1, double lat2, double lon2)
    {
        var dLat = ToRadians(lat2 - lat1);
        var dLon = ToRadians(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
              + Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadiusM * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>Distance from a point to the segment a-b, using a local flat-earth projection (fine at city scale).</summary>
    public static double PointToSegmentM(double lat, double lon, double aLat, double aLon, double bLat, double bLon)
    {
        var metresPerDegLat = Math.PI * EarthRadiusM / 180;
        var metresPerDegLon = metresPerDegLat * Math.Cos(ToRadians(lat));

        double px = (lon - aLon) * metresPerDegLon, py = (lat - aLat) * metresPerDegLat;
        double bx = (bLon - aLon) * metresPerDegLon, by = (bLat - aLat) * metresPerDegLat;
        var lengthSq = bx * bx + by * by;
        var t = lengthSq == 0 ? 0 : Math.Clamp((px * bx + py * by) / lengthSq, 0, 1);
        double dx = px - t * bx, dy = py - t * by;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double ToRadians(double degrees) => degrees * Math.PI / 180;
}
