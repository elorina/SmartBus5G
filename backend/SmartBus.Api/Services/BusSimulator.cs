using SmartBus.Api.Models;

namespace SmartBus.Api.Services;

public sealed class SimulationOptions
{
    /// <summary>Intervali i dërgimit të telemetrisë nga çdo OBU (ms).</summary>
    public int TickMilliseconds { get; set; } = 1000;
    /// <summary>Nëse true, autobusët simulohen vetëm 06:00–00:00; përndryshe gjithmonë (demo).</summary>
    public bool RespectServiceHours { get; set; }
    public int MaxBusesPerLine { get; set; } = 6;
    public int LayoverSeconds { get; set; } = 120;
}

/// <summary>
/// Simulon shtresën e terrenit: autobusë me GNSS (u-blox), APC (Hella Aglaia) dhe OBU (Teltonika TRB500)
/// që dërgojnë telemetri çdo sekondë. Përfshin trafik, orë piku, ndalesa dhe bllokada të rastësishme.
/// </summary>
public sealed class BusSimulator(
    ITelemetryBus bus,
    TransitNetwork network,
    SimulationOptions options,
    ILogger<BusSimulator> logger) : BackgroundService
{
    private readonly List<SimBus> _buses = [];
    private readonly Lock _lock = new();
    private readonly Random _rng = new();
    private volatile bool _started;

    /// <summary>
    /// Ndërron rrjetin dhe rindërton autobusët e simuluar në mënyrë atomike (nën të njëjtin lock me hapat e simulimit),
    /// që asnjë autobus të mos përdorë linjë që nuk ekziston më. Kthen numrin e autobusëve të rinj.
    /// </summary>
    public int ApplyNetwork(Action applyNetwork)
    {
        lock (_lock)
        {
            applyNetwork();
            if (!_started) return 0;
            _buses.Clear();
            Initialize();
            return _buses.Count;
        }
    }

    private sealed class SimBus
    {
        public required string Id;
        public required BusLine Line;
        public required double[][] StopDistances; // [drejtimi][indeksi i ndalesës]
        public int Dir;
        public double S;
        public double SpeedMs;
        public double CruiseMs;
        public DateTimeOffset TripStart;
        public DateTimeOffset DepartAt;
        public double Dwell;
        public double JamRemaining;
        public double JamFactor = 1;
        public int Passengers;
        public int NextStop;
        public int PendingBoarded;
        public int PendingAlighted;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        lock (_lock)
        {
            Initialize();
            _started = true;
        }
        logger.LogInformation("Simulatori i OBU-ve: {Count} autobusë në {Lines} linja", _buses.Count, network.Lines.Count);

        var dt = options.TickMilliseconds / 1000.0;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(options.TickMilliseconds));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                if (options.RespectServiceHours && !InService()) continue;
                var now = DateTimeOffset.UtcNow;
                List<TelemetryMessage> batch;
                lock (_lock)
                    batch = _buses.Select(b => Step(b, now, dt)).ToList();
                foreach (var m in batch) await bus.PublishAsync(m, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutdown normal
        }
    }

    /// <summary>Shkakton bllokadë trafiku në një linjë (për demonstrim te paneli i operatorit).</summary>
    public int TriggerIncident(string lineId, int seconds)
    {
        lock (_lock)
        {
            var affected = _buses.Where(b => b.Line.Id == lineId).ToList();
            foreach (var b in affected)
            {
                b.JamRemaining = seconds;
                b.JamFactor = 0.08;
            }
            return affected.Count;
        }
    }

    public void ClearIncidents()
    {
        lock (_lock)
            foreach (var b in _buses) { b.JamRemaining = 0; b.JamFactor = 1; }
    }

    private static bool InService()
    {
        var t = TimeOnly.FromDateTime(Clock.LocalNow.DateTime);
        return t >= Data.PrishtinaNetwork.ServiceStart && t <= Data.PrishtinaNetwork.ServiceEnd;
    }

    private static bool IsRushHour()
    {
        var h = Clock.LocalNow.Hour + Clock.LocalNow.Minute / 60.0;
        return h is >= 7 and < 9 or >= 15 and < 17.5;
    }

    private void Initialize()
    {
        var now = DateTimeOffset.UtcNow;
        var snap = network.Current;
        foreach (var line in snap.Lines.Values)
        {
            var route = snap.Routes[line.Id];
            var n = line.StationIds.Count;
            var forward = Enumerable.Range(0, n).Select(i => route.StationOffsets[i]).ToArray();
            var backward = Enumerable.Range(0, n).Select(i => route.Length - route.StationOffsets[n - 1 - i]).ToArray();
            double[][] stops = [forward, backward];

            var planned = snap.PlannedTripSeconds(line);
            var half = planned + options.LayoverSeconds;
            var cycle = 2 * half;
            var count = Math.Clamp((int)Math.Round(cycle / (line.FrequencyMinutes * 60.0)), 2, options.MaxBusesPerLine);
            var vPlan = line.PlannedSpeedKmh / 3.6;

            for (var k = 0; k < count; k++)
            {
                var phase = k * cycle / count;
                var dir = phase < half ? 0 : 1;
                var offset = dir == 0 ? phase : phase - half;
                var b = new SimBus
                {
                    Id = $"{line.Number}-{k + 1:00}",
                    Line = line,
                    StopDistances = stops,
                    CruiseMs = (30 + _rng.NextDouble() * 8) / 3.6,
                    Passengers = _rng.Next(10, 45),
                };
                if (offset < planned)
                {
                    b.Dir = dir;
                    b.S = offset * vPlan;
                    b.TripStart = now.AddSeconds(-offset);
                    b.DepartAt = b.TripStart;
                    b.SpeedMs = b.CruiseMs;
                    b.NextStop = Array.FindIndex(stops[dir], d => d > b.S);
                    if (b.NextStop < 0) b.NextStop = n - 1;
                }
                else
                {
                    // Në pushim te terminali – niset në drejtimin e kundërt.
                    b.Dir = 1 - dir;
                    b.S = 0;
                    b.TripStart = now.AddSeconds(half - offset);
                    b.DepartAt = b.TripStart;
                    b.NextStop = 1;
                }
                _buses.Add(b);
            }
        }
    }

    private TelemetryMessage Step(SimBus b, DateTimeOffset now, double dt)
    {
        var route = network.Routes[b.Line.Id];
        var stops = b.StopDistances[b.Dir];
        var last = stops.Length - 1;
        var vPlan = b.Line.PlannedSpeedKmh / 3.6;

        // Bllokada të rastësishme (më të shpeshta në orë piku)
        if (b.JamRemaining > 0)
        {
            b.JamRemaining -= dt;
            if (b.JamRemaining <= 0) b.JamFactor = 1;
        }
        else if (_rng.NextDouble() < dt / (IsRushHour() ? 500.0 : 1100.0))
        {
            b.JamRemaining = 60 + _rng.NextDouble() * 180;
            b.JamFactor = 0.1 + _rng.NextDouble() * 0.25;
        }

        if (now < b.DepartAt)
        {
            b.SpeedMs = 0; // pret nisjen te terminali
        }
        else if (b.Dwell > 0)
        {
            b.Dwell -= dt;
            b.SpeedMs = 0;
        }
        else if (b.S >= stops[last] - 0.5)
        {
            // Mbërriti në terminal: zbresin të gjithë, fillon udhëtimi i kthimit.
            b.PendingAlighted += b.Passengers;
            b.Passengers = 0;
            b.Dir = 1 - b.Dir;
            b.S = 0;
            b.NextStop = 1;
            b.TripStart = b.TripStart.AddSeconds(network.PlannedTripSeconds(b.Line) + options.LayoverSeconds);
            b.DepartAt = b.TripStart > now.AddSeconds(30) ? b.TripStart : now.AddSeconds(30);
            var boarding = Math.Min(b.Line.Capacity, _rng.Next(5, IsRushHour() ? 40 : 20));
            b.Passengers = boarding;
            b.PendingBoarded += boarding;
            b.SpeedMs = 0;
        }
        else
        {
            var ownDelay = ((now - b.TripStart).TotalSeconds * vPlan - b.S) / vPlan;
            var target = b.CruiseMs * (IsRushHour() ? 0.8 : 1.0) * b.JamFactor;
            if (ownDelay < -20) target *= 0.55;           // para orarit → ngadalëson
            else if (ownDelay > 30) target *= 1.12;       // me vonesë → përpiqet ta kompensojë
            target = Math.Min(target * (1 + (_rng.NextDouble() - 0.5) * 0.16), 50 / 3.6);

            var accel = target > b.SpeedMs ? 1.2 : 2.0;
            b.SpeedMs += Math.Clamp(target - b.SpeedMs, -accel * dt, accel * dt);
            b.SpeedMs = Math.Max(0, b.SpeedMs);

            var next = stops[Math.Min(b.NextStop, last)];
            var ds = b.SpeedMs * dt;
            if (b.S + ds >= next)
            {
                b.S = next;
                b.SpeedMs = 0;
                if (b.NextStop < last)
                {
                    ExchangePassengers(b);
                    var hold = ownDelay < -20 ? Math.Min(-ownDelay, 40) : 0;
                    b.Dwell = 12 + _rng.NextDouble() * 16 + hold;
                    b.NextStop++;
                }
            }
            else b.S += ds;
        }

        var s0 = b.Dir == 0 ? b.S : route.Length - b.S;
        var (lat, lng, heading) = route.At(s0);
        if (b.Dir == 1) heading = (heading + 180) % 360;
        // Zhurmë GNSS ~±3 m
        lat += (_rng.NextDouble() - 0.5) * 0.00005;
        lng += (_rng.NextDouble() - 0.5) * 0.00007;

        var msg = new TelemetryMessage
        {
            BusId = b.Id,
            LineId = b.Line.Id,
            Direction = b.Dir,
            TripStart = b.TripStart,
            Lat = lat,
            Lng = lng,
            SpeedKmh = b.SpeedMs * 3.6,
            Heading = heading,
            PassengersOnBoard = b.Passengers,
            Boarded = b.PendingBoarded,
            Alighted = b.PendingAlighted,
            Timestamp = now,
            Simulated = true,
        };
        b.PendingBoarded = 0;
        b.PendingAlighted = 0;
        return msg;
    }

    private void ExchangePassengers(SimBus b)
    {
        var alight = (int)Math.Round(b.Passengers * (0.1 + _rng.NextDouble() * 0.25));
        b.Passengers -= alight;
        var board = Math.Min(b.Line.Capacity - b.Passengers, _rng.Next(0, IsRushHour() ? 18 : 10));
        b.Passengers += board;
        b.PendingAlighted += alight;
        b.PendingBoarded += board;
    }
}
