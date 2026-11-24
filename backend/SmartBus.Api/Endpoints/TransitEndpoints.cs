using System.Text.Json;
using SmartBus.Api.Models;
using SmartBus.Api.Services;

namespace SmartBus.Api.Endpoints;

public static class TransitEndpoints
{
    public static void MapTransitEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/health", (TransitNetwork net) => Results.Ok(new
        {
            status = "ok",
            networkSource = net.Source,
            stations = net.Stations.Count,
            lines = net.Lines.Count,
            service = "SmartBus 5G Prishtina API",
            serverTime = DateTimeOffset.UtcNow,
            localTime = Clock.LocalNow.ToString("yyyy-MM-dd HH:mm:ss"),
            layers = new[] { "Field (OBU/IoT)", "RAN (gNodeB)", "Edge/MEC (UPF + procesori)", "Cloud (API, DB, broker)" }
        }));

        // Të dhënat statike për hartën: stacionet + linjat me gjeometrinë.
        api.MapGet("/network", (TransitNetwork network) =>
        {
            var net = network.Current;
            return Results.Ok(new
            {
                version = network.Version,
                stations = net.Stations.Values.OrderBy(s => s.Id),
                lines = net.Lines.Values.Select(l => LineDto(net, l)).ToList()
            });
        });

        api.MapGet("/lines", (TransitNetwork network) =>
        {
            var net = network.Current;
            return Results.Ok(net.Lines.Values.Select(l => LineDto(net, l)).ToList());
        });

        // Rinis stacionet dhe linjat nga SQL Server pa ristartuar serverin. Mbrohet me X-Api-Key (si /telemetry).
        api.MapPost("/admin/network/reload", async (HttpContext ctx, NetworkReloader reloader, IConfiguration cfg, ILogger<NetworkReloader> log) =>
        {
            var key = cfg["Telemetry:ApiKey"];
            if (string.IsNullOrEmpty(key) || ctx.Request.Headers["X-Api-Key"] != key)
                return Results.Unauthorized();
            try
            {
                return Results.Ok(await reloader.ReloadAsync());
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Reload i rrjetit dështoi; rrjeti aktual mbetet i pandryshuar.");
                return Results.Json(new { error = ex.Message, note = "Rrjeti aktual mbeti i pandryshuar." }, statusCode: 503);
            }
        });

        api.MapGet("/lines/{id}/schedule", (string id, TransitNetwork net, ScheduleService schedule) =>
            net.Lines.ContainsKey(id) ? Results.Ok(schedule.For(id)) : Results.NotFound());

        api.MapGet("/stations", (TransitNetwork network) =>
        {
            var net = network.Current;
            return Results.Ok(net.Stations.Values.Select(s => new
            {
                s.Id, s.Name, s.Lat, s.Lng,
                lines = net.LinesServing(s.Id).Select(l => new { l.Id, l.Number, l.Color }).ToList()
            }).ToList());
        });

        api.MapGet("/stations/{id}/arrivals", (string id, TransitNetwork net, EtaService eta) =>
            net.Stations.TryGetValue(id, out var st)
                ? Results.Ok(new { station = st, arrivals = eta.ArrivalsFor(id), serverTime = DateTimeOffset.UtcNow })
                : Results.NotFound());

        api.MapGet("/buses", (FleetState fleet, string? lineId) => Results.Ok(new
        {
            buses = Buses(fleet, lineId),
            serverTime = DateTimeOffset.UtcNow,
            latestAlertId = fleet.LatestAlertId
        }));

        api.MapGet("/buses/{id}", (string id, FleetState fleet) =>
            fleet.TryGet(id, out var b) ? Results.Ok(b.Snapshot) : Results.NotFound());

        api.MapGet("/alerts", (FleetState fleet, long? after) => Results.Ok(fleet.AlertsAfter(after ?? 0)));

        // Server-Sent Events: përditësime çdo 2.5 s (5G) ose 5 s (4G). Klienti kalon në polling nëse SSE dështon.
        api.MapGet("/stream/buses", async (HttpContext ctx, FleetState fleet, string? net, int? interval, string? lineId) =>
        {
            var profile = NetworkProfile.Resolve(ctx) ?? NetworkProfile.FiveG;
            var intervalMs = Math.Clamp(interval ?? profile.StreamIntervalMs, 500, 30_000);
            long lastAlert = long.TryParse(ctx.Request.Headers["Last-Event-ID"], out var l) ? l : fleet.LatestAlertId;

            ctx.Response.Headers.ContentType = "text/event-stream";
            ctx.Response.Headers.CacheControl = "no-cache";
            ctx.Response.Headers["X-Accel-Buffering"] = "no";
            ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>()?.DisableBuffering();

            var ct = ctx.RequestAborted;
            await ctx.Response.WriteAsync($"retry: 3000\n\n", ct);
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var payload = JsonSerializer.Serialize(new
                    {
                        buses = Buses(fleet, lineId),
                        serverTime = DateTimeOffset.UtcNow,
                        intervalMs,
                        network = profile.Name
                    }, JsonSerializerOptions.Web);
                    await ctx.Response.WriteAsync($"event: buses\ndata: {payload}\n\n", ct);

                    foreach (var a in fleet.AlertsAfter(lastAlert))
                    {
                        await ctx.Response.WriteAsync($"event: alert\nid: {a.Id}\ndata: {JsonSerializer.Serialize(a, JsonSerializerOptions.Web)}\n\n", ct);
                        lastAlert = a.Id;
                    }
                    await ctx.Response.Body.FlushAsync(ct);
                    await Task.Delay(intervalMs, ct);
                }
            }
            catch (OperationCanceledException) { /* klienti u shkëput */ }
        });

        // Vetëm për operatorin (JWT me rolin "operator").
        api.MapGet("/analytics/summary", (AnalyticsService a) => Results.Ok(a.Summary()))
            .RequireAuthorization(AuthSettings.OperatorPolicy);
        api.MapGet("/analytics/trend", (AnalyticsService a) => Results.Ok(a.Trend()))
            .RequireAuthorization(AuthSettings.OperatorPolicy);

        // Hyrja e telemetrisë nga OBU reale (p.sh. Teltonika TRB500 me HTTP POST / Node-RED).
        api.MapPost("/telemetry", async (HttpContext ctx, TelemetryMessage[] messages, ITelemetryBus bus, TransitNetwork net, IConfiguration cfg) =>
        {
            var key = cfg["Telemetry:ApiKey"];
            if (string.IsNullOrEmpty(key) || ctx.Request.Headers["X-Api-Key"] != key)
                return Results.Unauthorized();
            if (messages.Length is 0 or > 500)
                return Results.BadRequest(new { error = "Dërgo 1–500 mesazhe për kërkesë." });

            var accepted = 0;
            var errors = new List<string>();
            foreach (var m in messages)
            {
                if (!net.Lines.ContainsKey(m.LineId)) { errors.Add($"{m.BusId}: linjë e panjohur '{m.LineId}'"); continue; }
                if (m.Lat is < 42.5 or > 42.8 || m.Lng is < 21.0 or > 21.35) { errors.Add($"{m.BusId}: koordinata jashtë Prishtinës"); continue; }
                if (string.IsNullOrWhiteSpace(m.BusId) || m.BusId.Length > 32) { errors.Add("busId i pavlefshëm"); continue; }
                await bus.PublishAsync(m, ctx.RequestAborted);
                accepted++;
            }
            return Results.Ok(new { accepted, rejected = errors.Count, errors });
        });

        // Kontrolle të simulimit për demonstrim (paneli i operatorit).
        api.MapPost("/sim/incident", (IncidentRequest req, BusSimulator sim, TransitNetwork net) =>
        {
            if (!net.Lines.ContainsKey(req.LineId)) return Results.NotFound();
            var n = sim.TriggerIncident(req.LineId, Math.Clamp(req.Seconds ?? 240, 30, 900));
            return Results.Ok(new { affectedBuses = n });
        }).RequireAuthorization(AuthSettings.OperatorPolicy);
        api.MapPost("/sim/clear", (BusSimulator sim) => { sim.ClearIncidents(); return Results.Ok(); })
            .RequireAuthorization(AuthSettings.OperatorPolicy);
    }

    public sealed record IncidentRequest(string LineId, int? Seconds);

    private static IEnumerable<BusSnapshot> Buses(FleetState fleet, string? lineId) =>
        fleet.All().Select(b => b.Snapshot).Where(b => lineId is null || b.LineId == lineId);

    private static object LineDto(NetworkSnapshot net, BusLine l) => new
    {
        l.Id, l.Number, l.From, l.To, l.Color, l.FrequencyMinutes, l.PlannedSpeedKmh, l.Capacity, l.StationIds,
        lengthKm = Math.Round(net.Routes[l.Id].Length / 1000, 2),
        plannedTripMinutes = Math.Round(net.PlannedTripSeconds(l) / 60, 1),
        path = net.Routes[l.Id].Points.Select(p => new[] { p.Lat, p.Lng })
    };
}
