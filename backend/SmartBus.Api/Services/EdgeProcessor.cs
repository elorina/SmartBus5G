using SmartBus.Api.Models;

namespace SmartBus.Api.Services;

public static class StatusRules
{
    /// <summary>
    /// Sipas punimit: vonesë &lt; 1 min → "on-time", 1–5 min → "delayed", &gt; 5 min → "traffic-jam".
    /// </summary>
    public static BusStatus Classify(double delaySeconds) => delaySeconds switch
    {
        < 60 => BusStatus.OnTime,
        <= 300 => BusStatus.Delayed,
        _ => BusStatus.TrafficJam
    };

    /// <summary>
    /// Klasifikim me histerezë (±15 s) që statusi të mos "kërcejë" kur vonesa luhatet rreth kufirit.
    /// </summary>
    public static BusStatus Classify(double delaySeconds, BusStatus? previous)
    {
        var raw = Classify(delaySeconds);
        if (previous is null || raw >= previous) return raw;
        return previous switch
        {
            BusStatus.Delayed when delaySeconds >= 45 => BusStatus.Delayed,
            BusStatus.TrafficJam when delaySeconds >= 285 => BusStatus.TrafficJam,
            BusStatus.TrafficJam when delaySeconds >= 45 => BusStatus.Delayed,
            _ => raw
        };
    }

    public static string Label(BusStatus s) => s switch
    {
        BusStatus.OnTime => "në kohë",
        BusStatus.Delayed => "me vonesë",
        _ => "në bllokadë trafiku"
    };
}

/// <summary>
/// Shtresa MEC / Edge: konsumon telemetrinë e OBU-ve, projekton pozicionin GPS mbi rrugë,
/// llogarit vonesën (krahasim me orarin), statusin, stacionin e radhës dhe ETA-n.
/// </summary>
public sealed class EdgeProcessor(
    ITelemetryBus bus,
    TransitNetwork network,
    FleetState fleet,
    ILogger<EdgeProcessor> logger) : BackgroundService
{
    public const double DwellSecondsPerStop = 20;
    public const double MinEtaSpeedMs = 5 / 3.6;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var msg in bus.ReadAllAsync(stoppingToken))
            {
                try { Process(msg); }
                catch (Exception ex) { logger.LogWarning(ex, "Telemetri e pavlefshme nga {BusId}", msg.BusId); }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutdown normal
        }
    }

    public void Process(TelemetryMessage msg)
    {
        var net = network.Current; // një pamje koherente, edhe nëse rrjeti ndërrohet gjatë përpunimit
        if (!net.Lines.TryGetValue(msg.LineId, out var line)) return;
        var route = net.Routes[line.Id];
        var dir = msg.Direction == 1 ? 1 : 0;

        var s0 = route.Project(msg.Lat, msg.Lng);
        var progress = dir == 0 ? s0 : route.Length - s0;

        var plannedSpeedMs = line.PlannedSpeedKmh / 3.6;
        var elapsed = (msg.Timestamp - msg.TripStart).TotalSeconds;
        var plannedProgress = Math.Clamp(elapsed * plannedSpeedMs, 0, route.Length);
        var delay = (plannedProgress - progress) / plannedSpeedMs;

        fleet.TryGet(msg.BusId, out var prev);
        // Shpejtësia mesatare (EMA) vetëm kur autobusi lëviz – ndalesat shtohen veç si "dwell".
        var speedMs = msg.SpeedKmh / 3.6;
        var avg = prev?.AvgMovingSpeedMs ?? plannedSpeedMs * 1.5;
        if (speedMs > 0.5) avg = avg * 0.85 + speedMs * 0.15;

        var status = StatusRules.Classify(delay, prev?.Snapshot.Status);

        // Stacioni i radhës + ETA
        string? nextId = null;
        double? nextEta = null;
        for (var i = 0; i < line.StationIds.Count; i++)
        {
            var idx = dir == 0 ? i : line.StationIds.Count - 1 - i;
            var d = net.StationDistance(line.Id, idx, dir);
            if (d > progress + 5)
            {
                nextId = line.StationIds[idx];
                nextEta = (d - progress) / Math.Max(avg, MinEtaSpeedMs);
                break;
            }
        }

        var snapshot = new BusSnapshot
        {
            Id = msg.BusId,
            LineId = line.Id,
            LineNumber = line.Number,
            Direction = dir,
            Destination = net.Destination(line, dir),
            Lat = msg.Lat,
            Lng = msg.Lng,
            SpeedKmh = Math.Round(msg.SpeedKmh, 1),
            AvgSpeedKmh = Math.Round(avg * 3.6, 1),
            Heading = Math.Round(msg.Heading),
            Passengers = msg.PassengersOnBoard,
            Capacity = line.Capacity,
            OccupancyPct = Math.Round(100.0 * msg.PassengersOnBoard / line.Capacity, 1),
            DelaySeconds = Math.Round(delay),
            Status = status,
            NextStationId = nextId,
            NextStationName = nextId is null ? null : net.Stations[nextId].Name,
            NextStationEtaSeconds = nextEta is null ? null : Math.Round(nextEta.Value),
            ProgressPct = Math.Round(100 * progress / route.Length, 1),
            LastUpdated = msg.Timestamp,
            Simulated = msg.Simulated,
        };

        fleet.Upsert(new TrackedBus(snapshot, progress, msg.TripStart, avg, snapshot.Simulated));
        fleet.AddBoardings(line.Id, msg.Boarded);

        if (prev is not null && prev.Snapshot.Status != status)
        {
            var text = status == BusStatus.OnTime
                ? $"Linja {line.Number} ({msg.BusId}) është sërish në kohë."
                : $"Linja {line.Number} ({msg.BusId}) drejt {snapshot.Destination}: {StatusRules.Label(status)} (+{Math.Round(delay / 60)} min).";
            fleet.AddAlert(msg.BusId, line.Id, line.Number, prev.Snapshot.Status, status, delay, text);
        }
    }
}
