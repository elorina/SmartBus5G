using Microsoft.EntityFrameworkCore;
using SmartBus.Api.Data;
using SmartBus.Api.Models;

namespace SmartBus.Api.Services;

/// <summary>
/// Pamje e pandryshueshme e rrjetit (stacione, linja, gjeometri). Ndërrohet atomikisht gjatë reload,
/// ndaj kush e kap një herë <see cref="TransitNetwork.Current"/> punon gjithmonë me të dhëna koherente.
/// </summary>
public sealed class NetworkSnapshot
{
    public IReadOnlyDictionary<string, Station> Stations { get; }
    public IReadOnlyDictionary<string, BusLine> Lines { get; }
    public IReadOnlyDictionary<string, RouteGeometry> Routes { get; }
    /// <summary>"database" ose "built-in".</summary>
    public string Source { get; }
    public DateTimeOffset LoadedAt { get; } = DateTimeOffset.UtcNow;

    public NetworkSnapshot(IReadOnlyList<Station> stations, IReadOnlyList<BusLine> lines, string source)
    {
        Source = source;
        Stations = stations.ToDictionary(s => s.Id);
        Lines = lines.ToDictionary(l => l.Id);
        Routes = lines.ToDictionary(l => l.Id, l => BuildRoute(l));
    }

    /// <summary>Polilinja e linjës: stacionet bashkë me pikat e rrugës reale mes tyre (nëse ka të dhëna).</summary>
    private RouteGeometry BuildRoute(BusLine line)
    {
        var points = new List<(double Lat, double Lng)>();
        var stationIdx = new List<int>(line.StationIds.Count);
        for (var i = 0; i < line.StationIds.Count; i++)
        {
            if (i > 0) points.AddRange(RouteWaypoints.Between(line.StationIds[i - 1], line.StationIds[i]));
            var st = Stations[line.StationIds[i]];
            stationIdx.Add(points.Count);
            points.Add((st.Lat, st.Lng));
        }
        return new RouteGeometry(points, stationIdx);
    }

    /// <summary>Distanca e stacionit me indeks <paramref name="index"/> nga fillimi i udhëtimit në drejtimin e dhënë.</summary>
    public double StationDistance(string lineId, int index, int direction)
    {
        var route = Routes[lineId];
        var s = route.StationOffsets[index];
        return direction == 0 ? s : route.Length - s;
    }

    public string Destination(BusLine line, int direction) => direction == 0 ? line.To : line.From;

    public double PlannedTripSeconds(BusLine line) => Routes[line.Id].Length / (line.PlannedSpeedKmh / 3.6);

    public IEnumerable<BusLine> LinesServing(string stationId) =>
        Lines.Values.Where(l => l.StationIds.Contains(stationId));
}

/// <summary>Rrjeti urban: ngarkohet nga SQL Server në start dhe mund të ngarkohet përsëri me <see cref="Apply"/>.</summary>
public sealed class TransitNetwork
{
    private readonly IServiceScopeFactory _scopes;
    private volatile NetworkSnapshot _current;
    private long _version = 1;

    public TransitNetwork(IServiceScopeFactory scopes, ILogger<TransitNetwork> log)
    {
        _scopes = scopes;
        try
        {
            _current = LoadFromDatabase();
            log.LogInformation("Rrjeti u ngarkua nga SQL Server: {S} stacione, {L} linja.", _current.Stations.Count, _current.Lines.Count);
        }
        catch (Exception ex)
        {
            log.LogWarning("Rrjeti NUK u ngarkua nga baza ({Reason}). Po përdoren të dhënat e brendshme. Ekzekutoni skriptet /database/*.sql.", ex.Message);
            _current = new NetworkSnapshot(PrishtinaNetwork.Stations, PrishtinaNetwork.Lines, "built-in");
        }
    }

    /// <summary>Pamja aktuale. Kapeni një herë për çdo veprim që lexon disa fusha.</summary>
    public NetworkSnapshot Current => _current;
    /// <summary>Rritet sa herë që rrjeti ndërrohet.</summary>
    public long Version => Interlocked.Read(ref _version);

    public IReadOnlyDictionary<string, Station> Stations => _current.Stations;
    public IReadOnlyDictionary<string, BusLine> Lines => _current.Lines;
    public IReadOnlyDictionary<string, RouteGeometry> Routes => _current.Routes;
    public string Source => _current.Source;

    public double StationDistance(string lineId, int index, int direction) => _current.StationDistance(lineId, index, direction);
    public string Destination(BusLine line, int direction) => _current.Destination(line, direction);
    public double PlannedTripSeconds(BusLine line) => _current.PlannedTripSeconds(line);
    public IEnumerable<BusLine> LinesServing(string stationId) => _current.LinesServing(stationId);

    /// <summary>Lexon dhe vleftëson rrjetin nga baza pa e ndryshuar rrjetin aktual. Hedh përjashtim nëse të dhënat nuk vlejnë.</summary>
    public NetworkSnapshot LoadFromDatabase()
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var stations = db.Stations.AsNoTracking().OrderBy(s => s.Id).ToList()
            .Select(s => new Station(s.Id, s.Name, (double)s.Lat, (double)s.Lng)).ToList();
        if (stations.Count == 0) throw new InvalidOperationException("Tabela Stations është bosh.");

        var order = db.LineStations.AsNoTracking().OrderBy(x => x.LineId).ThenBy(x => x.Seq).ToList()
            .GroupBy(x => x.LineId).ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(x => x.StationId).ToList());

        var known = stations.Select(s => s.Id).ToHashSet();
        var lines = db.Lines.AsNoTracking().ToList()
            .OrderBy(l => int.TryParse(l.Number, out var n) ? n : int.MaxValue).ThenBy(l => l.Number)
            .Select(l => new BusLine(l.Id, l.Number, l.FromName, l.ToName, l.Color.Trim(), l.FrequencyMinutes,
                l.PlannedSpeedKmh, l.Capacity, order.GetValueOrDefault(l.Id) ?? []))
            .ToList();
        if (lines.Count == 0) throw new InvalidOperationException("Tabela Lines është bosh.");

        foreach (var l in lines)
        {
            if (l.StationIds.Count < 2) throw new InvalidOperationException($"Linja {l.Number} ka më pak se 2 stacione.");
            var missing = l.StationIds.FirstOrDefault(id => !known.Contains(id));
            if (missing is not null) throw new InvalidOperationException($"Linja {l.Number} referon stacion të panjohur {missing}.");
        }
        return new NetworkSnapshot(stations, lines, "database");
    }

    /// <summary>Ndërron rrjetin aktual. Thirret nga <see cref="NetworkReloader"/> brenda lock-ut të simulatorit.</summary>
    public void Apply(NetworkSnapshot snapshot)
    {
        _current = snapshot;
        Interlocked.Increment(ref _version);
    }
}

public sealed record NetworkReloadResult(
    long Version, string Source, DateTimeOffset LoadedAt,
    int StationsBefore, int StationsAfter, int LinesBefore, int LinesAfter, int SimulatedBuses);

/// <summary>Rinis rrjetin nga baza pa ndalur serverin: vleftëson, ndërron, rindërton simulatorin dhe pastron flotën.</summary>
public sealed class NetworkReloader(TransitNetwork network, BusSimulator simulator, FleetState fleet, ILogger<NetworkReloader> log)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Hedh përjashtim nëse baza s'arrihet ose të dhënat s'vlejnë; në atë rast rrjeti aktual mbetet i paprekur.</summary>
    public async Task<NetworkReloadResult> ReloadAsync()
    {
        await _gate.WaitAsync();
        try
        {
            var before = network.Current;
            var snapshot = await Task.Run(network.LoadFromDatabase);
            var buses = simulator.ApplyNetwork(() => network.Apply(snapshot));
            fleet.ClearBuses();
            log.LogInformation("Rrjeti u rinis: {S} stacione, {L} linja, {B} autobusë të simuluar.",
                snapshot.Stations.Count, snapshot.Lines.Count, buses);
            return new NetworkReloadResult(network.Version, snapshot.Source, snapshot.LoadedAt,
                before.Stations.Count, snapshot.Stations.Count, before.Lines.Count, snapshot.Lines.Count, buses);
        }
        finally { _gate.Release(); }
    }
}

public static class Clock
{
    private static readonly TimeZoneInfo Tz = Resolve();

    private static TimeZoneInfo Resolve()
    {
        foreach (var id in new[] { "Europe/Belgrade", "Central Europe Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
        }
        return TimeZoneInfo.Local;
    }

    /// <summary>Ora lokale e Prishtinës (CET/CEST).</summary>
    public static DateTimeOffset LocalNow => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Tz);

    public static TimeZoneInfo Zone => Tz;
}
