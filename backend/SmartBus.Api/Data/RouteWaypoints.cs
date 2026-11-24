using System.Reflection;
using System.Text.Json;

namespace SmartBus.Api.Data;

/// <summary>
/// Pikat e ndërmjetme të rrugës reale (OpenStreetMap, përmes OSRM) mes çdo dy stacioneve të njëpasnjëshme.
/// Çelësi është "A>B"; drejtimi i kundërt përdor të njëjtat pika në renditje të kundërt.
/// Çifti pa të dhëna mbetet vijë e drejtë (sjellja e vjetër), ndaj funksionon edhe me stacione nga SQL Server.
/// Skedari <c>route-waypoints.json</c> gjenerohet nga <c>tools/generate_route_waypoints.py</c>.
/// </summary>
public static class RouteWaypoints
{
    private static readonly Lazy<IReadOnlyDictionary<string, (double Lat, double Lng)[]>> Data = new(Load);

    /// <summary>Pikat e ndërmjetme (pa stacionet vetë) nga <paramref name="fromId"/> te <paramref name="toId"/>.</summary>
    public static IReadOnlyList<(double Lat, double Lng)> Between(string fromId, string toId)
    {
        if (Data.Value.TryGetValue($"{fromId}>{toId}", out var forward)) return forward;
        if (Data.Value.TryGetValue($"{toId}>{fromId}", out var back)) return back.Reverse().ToArray();
        return [];
    }

    private static IReadOnlyDictionary<string, (double Lat, double Lng)[]> Load()
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream("route-waypoints.json");
        if (stream is null) return new Dictionary<string, (double, double)[]>();

        var raw = JsonSerializer.Deserialize<Dictionary<string, double[][]>>(stream) ?? [];
        return raw.ToDictionary(
            kv => kv.Key,
            kv => kv.Value.Where(p => p.Length == 2).Select(p => (p[0], p[1])).ToArray());
    }
}
