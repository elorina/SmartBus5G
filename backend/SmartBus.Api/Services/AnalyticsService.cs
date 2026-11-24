using SmartBus.Api.Models;

namespace SmartBus.Api.Services;

public sealed record LineStats(
    string LineId, string Number, string Color, string Name, int ActiveBuses,
    double AvgDelaySeconds, double MaxDelaySeconds, double AvgOccupancyPct, int BoardingsToday,
    int OnTime, int Delayed, int TrafficJam);

public sealed record AnalyticsSummary(
    int ActiveBuses, double AvgDelaySeconds, double OnTimePct, double AvgOccupancyPct,
    int BoardingsToday, IReadOnlyDictionary<string, int> StatusDistribution,
    IReadOnlyList<LineStats> Lines, DateTimeOffset GeneratedAt);

public sealed record TrendPoint(
    DateTimeOffset Time, int ActiveBuses, double AvgDelaySeconds, double OnTimePct, double AvgOccupancyPct);

/// <summary>Përmbledhje analitike për operatorët (KPI, shpërndarja e statusit, trendet).</summary>
public sealed class AnalyticsService(TransitNetwork network, FleetState fleet)
{
    private readonly LinkedList<TrendPoint> _trend = new();
    private readonly Lock _lock = new();

    public AnalyticsSummary Summary()
    {
        var buses = fleet.All().Select(b => b.Snapshot).ToList();
        var boardings = fleet.BoardingsToday;

        var lines = network.Lines.Values.Select(l =>
        {
            var lb = buses.Where(b => b.LineId == l.Id).ToList();
            return new LineStats(
                l.Id, l.Number, l.Color, $"{l.From} → {l.To}", lb.Count,
                lb.Count == 0 ? 0 : Math.Round(lb.Average(b => Math.Max(0, b.DelaySeconds))),
                lb.Count == 0 ? 0 : lb.Max(b => Math.Max(0, b.DelaySeconds)),
                lb.Count == 0 ? 0 : Math.Round(lb.Average(b => b.OccupancyPct), 1),
                boardings.TryGetValue(l.Id, out var n) ? n : 0,
                lb.Count(b => b.Status == BusStatus.OnTime),
                lb.Count(b => b.Status == BusStatus.Delayed),
                lb.Count(b => b.Status == BusStatus.TrafficJam));
        }).ToList();

        return new AnalyticsSummary(
            buses.Count,
            buses.Count == 0 ? 0 : Math.Round(buses.Average(b => Math.Max(0, b.DelaySeconds))),
            buses.Count == 0 ? 0 : Math.Round(100.0 * buses.Count(b => b.Status == BusStatus.OnTime) / buses.Count, 1),
            buses.Count == 0 ? 0 : Math.Round(buses.Average(b => b.OccupancyPct), 1),
            boardings.Values.Sum(),
            new Dictionary<string, int>
            {
                ["on-time"] = buses.Count(b => b.Status == BusStatus.OnTime),
                ["delayed"] = buses.Count(b => b.Status == BusStatus.Delayed),
                ["traffic-jam"] = buses.Count(b => b.Status == BusStatus.TrafficJam),
            },
            lines,
            DateTimeOffset.UtcNow);
    }

    public void RecordTrendPoint()
    {
        var s = Summary();
        lock (_lock)
        {
            _trend.AddLast(new TrendPoint(s.GeneratedAt, s.ActiveBuses, s.AvgDelaySeconds, s.OnTimePct, s.AvgOccupancyPct));
            while (_trend.Count > 240) _trend.RemoveFirst(); // 2 orë me pikë çdo 30 s
        }
    }

    public IReadOnlyList<TrendPoint> Trend()
    {
        lock (_lock) return _trend.ToList();
    }
}

public sealed class TrendRecorder(AnalyticsService analytics) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
            do analytics.RecordTrendPoint();
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutdown normal
        }
    }
}
