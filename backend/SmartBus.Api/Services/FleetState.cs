using System.Collections.Concurrent;
using SmartBus.Api.Models;

namespace SmartBus.Api.Services;

/// <summary>Gjendja e brendshme e gjurmimit për një autobus (e pandryshueshme – zëvendësohet atomikisht).</summary>
public sealed record TrackedBus(
    BusSnapshot Snapshot,
    double ProgressMeters,
    DateTimeOffset TripStart,
    double AvgMovingSpeedMs,
    bool Simulated);

/// <summary>Gjendja aktuale e flotës + njoftimet + numëruesit APC.</summary>
public sealed class FleetState
{
    private readonly ConcurrentDictionary<string, TrackedBus> _buses = new();
    private readonly ConcurrentDictionary<string, int> _boardingsToday = new();
    private readonly LinkedList<BusAlert> _alerts = new();
    private readonly Lock _alertLock = new();
    private long _alertSeq;
    private DateOnly _countersDay = DateOnly.FromDateTime(Clock.LocalNow.DateTime);

    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(60);

    public void Upsert(TrackedBus bus) => _buses[bus.Snapshot.Id] = bus;

    /// <summary>Heq autobusët e gjurmuar (pas ndërrimit të rrjetit); njoftimet dhe numëruesit mbeten.</summary>
    public void ClearBuses() => _buses.Clear();

    public bool TryGet(string id, out TrackedBus bus) => _buses.TryGetValue(id, out bus!);

    public IReadOnlyList<TrackedBus> All()
    {
        var cutoff = DateTimeOffset.UtcNow - StaleAfter;
        foreach (var (id, b) in _buses)
            if (b.Snapshot.LastUpdated < cutoff) _buses.TryRemove(id, out _);
        return _buses.Values.OrderBy(b => b.Snapshot.LineId).ThenBy(b => b.Snapshot.Id).ToList();
    }

    public void AddBoardings(string lineId, int count)
    {
        var today = DateOnly.FromDateTime(Clock.LocalNow.DateTime);
        if (today != _countersDay)
        {
            _boardingsToday.Clear();
            _countersDay = today;
        }
        if (count > 0) _boardingsToday.AddOrUpdate(lineId, count, (_, v) => v + count);
    }

    public IReadOnlyDictionary<string, int> BoardingsToday => _boardingsToday;

    public BusAlert AddAlert(string busId, string lineId, string lineNumber, BusStatus from, BusStatus to, double delay, string message)
    {
        lock (_alertLock)
        {
            var alert = new BusAlert(++_alertSeq, busId, lineId, lineNumber, from, to, delay, message, DateTimeOffset.UtcNow);
            _alerts.AddLast(alert);
            while (_alerts.Count > 200) _alerts.RemoveFirst();
            return alert;
        }
    }

    public IReadOnlyList<BusAlert> AlertsAfter(long afterId, int max = 50)
    {
        lock (_alertLock)
            return _alerts.Where(a => a.Id > afterId).TakeLast(max).ToList();
    }

    public long LatestAlertId
    {
        get { lock (_alertLock) return _alertSeq; }
    }
}
