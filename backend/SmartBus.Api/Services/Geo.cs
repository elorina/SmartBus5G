namespace SmartBus.Api.Services;

public static class Geo
{
    private const double EarthRadiusM = 6_371_000;

    /// <summary>Formula Haversine – distanca në metra ndërmjet dy pikave.</summary>
    public static double Haversine(double lat1, double lng1, double lat2, double lng2)
    {
        var dLat = ToRad(lat2 - lat1);
        var dLng = ToRad(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) *
                Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return 2 * EarthRadiusM * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    public static double Bearing(double lat1, double lng1, double lat2, double lng2)
    {
        var y = Math.Sin(ToRad(lng2 - lng1)) * Math.Cos(ToRad(lat2));
        var x = Math.Cos(ToRad(lat1)) * Math.Sin(ToRad(lat2)) -
                Math.Sin(ToRad(lat1)) * Math.Cos(ToRad(lat2)) * Math.Cos(ToRad(lng2 - lng1));
        return (ToDeg(Math.Atan2(y, x)) + 360) % 360;
    }

    public static double ToRad(double deg) => deg * Math.PI / 180;
    public static double ToDeg(double rad) => rad * 180 / Math.PI;
}

/// <summary>
/// Gjeometria e një linje: polilinjë me distanca kumulative, për interpolim
/// (simulatori) dhe projektim të pozicionit GPS mbi rrugë (Edge).
/// </summary>
public sealed class RouteGeometry
{
    public IReadOnlyList<(double Lat, double Lng)> Points { get; }
    /// <summary>Distanca kumulative (m) e çdo pike nga fillimi, në drejtimin 0.</summary>
    public IReadOnlyList<double> Cumulative { get; }
    public double Length { get; }

    /// <summary>Distanca (m) e secilit stacioni nga fillimi, në drejtimin 0. Pikat e ndërmjetme të rrugës nuk janë stacione.</summary>
    public IReadOnlyList<double> StationOffsets { get; }

    /// <param name="points">Polilinja e plotë (stacionet + pikat e ndërmjetme të rrugës).</param>
    /// <param name="stationPointIndices">Indeksi i secilit stacion brenda <paramref name="points"/>; nëse mungon, çdo pikë është stacion.</param>
    public RouteGeometry(IReadOnlyList<(double Lat, double Lng)> points, IReadOnlyList<int>? stationPointIndices = null)
    {
        Points = points;
        var cum = new double[points.Count];
        for (var i = 1; i < points.Count; i++)
            cum[i] = cum[i - 1] + Geo.Haversine(points[i - 1].Lat, points[i - 1].Lng, points[i].Lat, points[i].Lng);
        Cumulative = cum;
        Length = cum[^1];
        StationOffsets = (stationPointIndices ?? Enumerable.Range(0, points.Count).ToArray()).Select(i => cum[i]).ToArray();
    }

    /// <summary>Pozicioni dhe drejtimi në distancën <paramref name="s"/> (drejtimi 0).</summary>
    public (double Lat, double Lng, double Heading) At(double s)
    {
        s = Math.Clamp(s, 0, Length);
        var i = 1;
        while (i < Points.Count - 1 && Cumulative[i] < s) i++;
        var a = Points[i - 1];
        var b = Points[i];
        var segLen = Cumulative[i] - Cumulative[i - 1];
        var t = segLen <= 0 ? 0 : (s - Cumulative[i - 1]) / segLen;
        return (a.Lat + (b.Lat - a.Lat) * t, a.Lng + (b.Lng - a.Lng) * t, Geo.Bearing(a.Lat, a.Lng, b.Lat, b.Lng));
    }

    /// <summary>Projekton një pikë GPS në rrugë dhe kthen distancën përgjatë saj (drejtimi 0).</summary>
    public double Project(double lat, double lng)
    {
        // Projeksion lokal ekuidistant – i mjaftueshëm në shkallë qyteti.
        var cosLat = Math.Cos(Geo.ToRad(lat));
        double bestDist = double.MaxValue, bestS = 0;
        for (var i = 1; i < Points.Count; i++)
        {
            var (ax, ay) = (Points[i - 1].Lng * cosLat, Points[i - 1].Lat);
            var (bx, by) = (Points[i].Lng * cosLat, Points[i].Lat);
            var (px, py) = (lng * cosLat, lat);
            var (dx, dy) = (bx - ax, by - ay);
            var len2 = dx * dx + dy * dy;
            var t = len2 == 0 ? 0 : Math.Clamp(((px - ax) * dx + (py - ay) * dy) / len2, 0, 1);
            var (qx, qy) = (ax + t * dx, ay + t * dy);
            var d = (px - qx) * (px - qx) + (py - qy) * (py - qy);
            if (d < bestDist)
            {
                bestDist = d;
                bestS = Cumulative[i - 1] + t * (Cumulative[i] - Cumulative[i - 1]);
            }
        }
        return bestS;
    }
}
