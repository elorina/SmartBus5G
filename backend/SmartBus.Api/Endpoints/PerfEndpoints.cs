using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartBus.Api.Data;
using SmartBus.Api.Services;

namespace SmartBus.Api.Endpoints;

public static class PerfEndpoints
{
    public sealed record SampleDto(
        int Seq, DateTimeOffset Timestamp, double ClientLatencyMs, double ServerProcessingMs,
        double RenderMs, int ResponseBytes, bool Success, string? Error);

    public sealed record CreateSessionDto(
        string Tag, string? EmulatedMode, string StationId, double DurationMinutes, double IntervalSeconds,
        DateTimeOffset StartedAt, DateTimeOffset EndedAt,
        string? DetectedNetworkType, string? DetectedEffectiveType, double? DetectedDownlinkMbps, double? DetectedRttMs,
        string? Note, List<SampleDto> Samples);

    public static void MapPerfEndpoints(this IEndpointRouteBuilder app)
    {
        var perf = app.MapGroup("/api/perf");

        // Endpoint-i që matet: kthen mbërritjet për stacionin + kohën e përpunimit në server.
        perf.MapGet("/probe", (HttpContext ctx, string stationId, EtaService eta, TransitNetwork net) =>
        {
            var sw = Stopwatch.StartNew();
            if (!net.Stations.TryGetValue(stationId, out var station)) return Results.NotFound();
            var arrivals = eta.ArrivalsFor(stationId, 20);
            sw.Stop();
            var serverMs = Math.Round(sw.Elapsed.TotalMilliseconds, 3);
            ctx.Response.Headers["Server-Timing"] = $"app;dur={serverMs.ToString(CultureInfo.InvariantCulture)}";
            ctx.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { station, arrivals, serverMs, serverTime = DateTimeOffset.UtcNow });
        });

        perf.MapPost("/sessions", async (CreateSessionDto dto, HttpContext ctx, AppDbContext db) =>
        {
            var tag = dto.Tag?.Trim().ToUpperInvariant();
            if (tag is not ("4G" or "5G")) return Results.BadRequest(new { error = "Tag duhet të jetë 4G ose 5G." });
            if (dto.Samples is null || dto.Samples.Count == 0) return Results.BadRequest(new { error = "Sesioni nuk ka mostra." });
            if (dto.Samples.Count > 20_000) return Results.BadRequest(new { error = "Shumë mostra (max 20 000)." });

            var session = new PerfSession
            {
                Tag = tag,
                EmulatedMode = dto.EmulatedMode is "4G" or "5G" ? dto.EmulatedMode : null,
                StationId = dto.StationId,
                DurationMinutes = dto.DurationMinutes,
                IntervalSeconds = dto.IntervalSeconds,
                StartedAt = dto.StartedAt,
                EndedAt = dto.EndedAt,
                DetectedNetworkType = Trim(dto.DetectedNetworkType, 32),
                DetectedEffectiveType = Trim(dto.DetectedEffectiveType, 16),
                DetectedDownlinkMbps = dto.DetectedDownlinkMbps,
                DetectedRttMs = dto.DetectedRttMs,
                UserAgent = Trim(ctx.Request.Headers.UserAgent.ToString(), 512),
                Note = Trim(dto.Note, 500),
                Samples = dto.Samples.Select(s => new PerfSample
                {
                    Seq = s.Seq,
                    Timestamp = s.Timestamp,
                    ClientLatencyMs = s.ClientLatencyMs,
                    ServerProcessingMs = s.ServerProcessingMs,
                    NetworkLatencyMs = Math.Max(0, s.ClientLatencyMs - s.ServerProcessingMs),
                    RenderMs = s.RenderMs,
                    ResponseBytes = s.ResponseBytes,
                    Success = s.Success,
                    Error = Trim(s.Error, 300),
                }).ToList()
            };
            db.PerfSessions.Add(session);
            await db.SaveChangesAsync();
            return Results.Created($"/api/perf/sessions/{session.Id}", Summary(session));
        });

        perf.MapGet("/sessions", async (AppDbContext db) =>
        {
            var sessions = await db.PerfSessions.Include(s => s.Samples).AsNoTracking().ToListAsync();
            return Results.Ok(sessions.OrderByDescending(s => s.StartedAt).Select(Summary));
        });

        perf.MapGet("/sessions/{id:guid}", async (Guid id, AppDbContext db) =>
        {
            var s = await db.PerfSessions.Include(x => x.Samples).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            return s is null ? Results.NotFound() : Results.Ok(new { session = Summary(s), samples = s.Samples.OrderBy(x => x.Seq) });
        });

        perf.MapDelete("/sessions/{id:guid}", async (Guid id, AppDbContext db) =>
        {
            var n = await db.PerfSessions.Where(x => x.Id == id).ExecuteDeleteAsync();
            return n == 0 ? Results.NotFound() : Results.NoContent();
        });

        // Krahasimi 4G vs 5G: të gjitha mostrat e grupuara sipas etiketës së sesionit.
        perf.MapGet("/compare", async (AppDbContext db) =>
        {
            var sessions = await db.PerfSessions.Include(s => s.Samples).AsNoTracking().ToListAsync();
            var byTag = sessions.GroupBy(s => s.Tag).ToDictionary(
                g => g.Key,
                g => new { sessions = g.Count(), metrics = PerfStats.Compute(g.SelectMany(s => s.Samples).ToList()) });

            object? improvement = null;
            if (byTag.TryGetValue("4G", out var g4) && byTag.TryGetValue("5G", out var g5))
            {
                var a = g4.metrics; var b = g5.metrics;
                improvement = new
                {
                    networkLatencyPct = PerfStats.Improvement(a.AvgNetworkLatencyMs, b.AvgNetworkLatencyMs),
                    p95LatencyPct = PerfStats.Improvement(a.P95NetworkLatencyMs, b.P95NetworkLatencyMs),
                    stdDevPct = PerfStats.Improvement(a.StdDevNetworkLatencyMs, b.StdDevNetworkLatencyMs),
                    variancePct = PerfStats.Improvement(a.VarianceNetworkLatencyMs2, b.VarianceNetworkLatencyMs2),
                    jitterPct = PerfStats.Improvement(a.JitterMs, b.JitterMs),
                    throughputPct = PerfStats.Improvement(a.ThroughputKbps, b.ThroughputKbps, higherIsBetter: true),
                    clientLatencyPct = PerfStats.Improvement(a.AvgClientLatencyMs, b.AvgClientLatencyMs),
                };
            }
            return Results.Ok(new { byTag, improvement });
        });

        // Histogramë e vonesës së rrjetit (PerfSamples të suksesshme) për 4G dhe 5G me kosha të përbashkëta.
        perf.MapGet("/histogram", async (AppDbContext db, int? bins) =>
        {
            var rows = await db.PerfSessions.AsNoTracking()
                .SelectMany(s => s.Samples.Where(x => x.Success).Select(x => new { s.Tag, x.NetworkLatencyMs }))
                .ToListAsync();
            var v4 = rows.Where(r => r.Tag == "4G").Select(r => r.NetworkLatencyMs).ToList();
            var v5 = rows.Where(r => r.Tag == "5G").Select(r => r.NetworkLatencyMs).ToList();
            return Results.Ok(PerfStats.Histogram(v4, v5, bins ?? 20));
        });

        perf.MapGet("/sessions/{id:guid}/export", async (Guid id, string? format, AppDbContext db) =>
        {
            var s = await db.PerfSessions.Include(x => x.Samples).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            var name = $"smartbus-perf-{s.Tag}-{s.StartedAt:yyyyMMdd-HHmm}";

            if (string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
            {
                var json = System.Text.Json.JsonSerializer.Serialize(
                    new { session = Summary(s), samples = s.Samples.OrderBy(x => x.Seq) },
                    new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerOptions.Web) { WriteIndented = true });
                return Results.File(Encoding.UTF8.GetBytes(json), "application/json", $"{name}.json");
            }

            var sb = new StringBuilder();
            sb.AppendLine("session_id,tag,emulated,seq,timestamp,client_latency_ms,server_ms,network_latency_ms,render_ms,response_bytes,success,error");
            foreach (var x in s.Samples.OrderBy(x => x.Seq))
            {
                sb.AppendLine(string.Join(',',
                    s.Id, s.Tag, s.EmulatedMode ?? "", x.Seq, x.Timestamp.ToString("o"),
                    F(x.ClientLatencyMs), F(x.ServerProcessingMs), F(x.NetworkLatencyMs), F(x.RenderMs),
                    x.ResponseBytes, x.Success ? 1 : 0, Csv(x.Error)));
            }
            return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv", $"{name}.csv");
        });
    }

    private static object Summary(PerfSession s) => new
    {
        s.Id, s.Tag, s.EmulatedMode, s.StationId, s.DurationMinutes, s.IntervalSeconds, s.StartedAt, s.EndedAt,
        s.DetectedNetworkType, s.DetectedEffectiveType, s.DetectedDownlinkMbps, s.DetectedRttMs, s.Note,
        metrics = PerfStats.Compute(s.Samples)
    };

    private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    private static string Csv(string? v) => string.IsNullOrEmpty(v) ? "" : $"\"{v.Replace("\"", "\"\"")}\"";
    private static string? Trim(string? v, int max) => v is null ? null : v.Length <= max ? v : v[..max];
}
