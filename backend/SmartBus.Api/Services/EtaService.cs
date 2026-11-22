using SmartBus.Api.Data;
using SmartBus.Api.Models;

namespace SmartBus.Api.Services;

/// <summary>Llogarit mbërritjet (ETA) për një stacion bazuar në distancën përgjatë rrugës dhe shpejtësinë mesatare.</summary>
public sealed class EtaService(TransitNetwork network, FleetState fleet)
{
    public IReadOnlyList<Arrival> ArrivalsFor(string stationId, int max = 12)
    {
        var now = DateTimeOffset.UtcNow;
        var result = new List<Arrival>();
        var net = network.Current;
        if (!net.Stations.TryGetValue(stationId, out var station)) return result;

        foreach (var tb in fleet.All())
        {
            var bus = tb.Snapshot;
            if (!net.Lines.TryGetValue(bus.LineId, out var line)) continue; // linjë e hequr pas reload
            var idx = IndexOf(line, stationId);
            if (idx < 0) continue;

            var dir = bus.Direction;
            var stationDist = net.StationDistance(line.Id, idx, dir);
            var vPlan = line.PlannedSpeedKmh / 3.6;
            var speed = Math.Max(tb.AvgMovingSpeedMs, EdgeProcessor.MinEtaSpeedMs);
            var waiting = tb.TripStart > now && tb.ProgressMeters < 5 ? (tb.TripStart - now).TotalSeconds : 0;

            double eta;
            if (stationDist > tb.ProgressMeters + 5)
            {
                var remaining = stationDist - tb.ProgressMeters;
                var intermediate = CountStopsBetween(net, line, dir, tb.ProgressMeters, stationDist);
                eta = waiting + remaining / speed + intermediate * EdgeProcessor.DwellSecondsPerStop;
            }
            else if (stationDist < 5 && waiting > 0)
            {
                eta = waiting; // nisje nga terminali
            }
            else continue;

            var scheduled = tb.TripStart.AddSeconds(stationDist / vPlan);
            var estimated = now.AddSeconds(eta);
            var delay = Math.Max(0, (estimated - scheduled).TotalSeconds);

            result.Add(new Arrival(
                bus.Id, line.Id, line.Number, line.Color, bus.Destination,
                Math.Round(eta), scheduled, estimated, Math.Round(delay),
                StatusRules.Classify(delay), bus.OccupancyPct,
                Math.Round(Geo.Haversine(bus.Lat, bus.Lng, station.Lat, station.Lng))));
        }

        return result.OrderBy(a => a.EtaSeconds).Take(max).ToList();
    }

    private static int IndexOf(BusLine line, string stationId)
    {
        for (var i = 0; i < line.StationIds.Count; i++)
            if (line.StationIds[i] == stationId) return i;
        return -1;
    }

    private static int CountStopsBetween(NetworkSnapshot net, BusLine line, int dir, double from, double to)
    {
        var count = 0;
        for (var i = 0; i < line.StationIds.Count; i++)
        {
            var d = net.StationDistance(line.Id, i, dir);
            if (d > from + 5 && d < to - 5) count++;
        }
        return count;
    }
}

public sealed record LineSchedule(
    string LineId, string Number, int Direction, string From, string To,
    int FrequencyMinutes, double PlannedTripMinutes, IReadOnlyList<string> Departures, IReadOnlyList<string> Next);

/// <summary>Orari i nisjeve 06:00 – 00:00 me frekuencën e secilës linjë.</summary>
public sealed class ScheduleService(TransitNetwork network)
{
    public IReadOnlyList<LineSchedule> For(string lineId)
    {
        var net = network.Current;
        if (!net.Lines.TryGetValue(lineId, out var line)) return [];
        var nowLocal = TimeOnly.FromDateTime(Clock.LocalNow.DateTime);
        var tripMin = Math.Round(net.PlannedTripSeconds(line) / 60, 1);

        return new[] { 0, 1 }.Select(dir =>
        {
            var deps = new List<TimeOnly>();
            // Drejtimi i kthimit zhvendoset për gjysmë frekuence që nisjet të mos përputhen.
            var t = PrishtinaNetwork.ServiceStart.AddMinutes(dir == 0 ? 0 : line.FrequencyMinutes / 2.0);
            var end = PrishtinaNetwork.ServiceEnd;
            var guard = 0;
            while (t <= end && t >= PrishtinaNetwork.ServiceStart && guard++ < 1000)
            {
                deps.Add(t);
                t = t.AddMinutes(line.FrequencyMinutes);
            }
            var list = deps.Select(d => d.ToString("HH:mm")).ToList();
            var next = deps.Where(d => d >= nowLocal).Take(3).Select(d => d.ToString("HH:mm")).ToList();
            return new LineSchedule(line.Id, line.Number, dir,
                dir == 0 ? line.From : line.To, dir == 0 ? line.To : line.From,
                line.FrequencyMinutes, tripMin, list, next);
        }).ToList();
    }
}
