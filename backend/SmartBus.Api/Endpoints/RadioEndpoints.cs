using SmartBus.Api.Services;

namespace SmartBus.Api.Endpoints;

/// <summary>Endpoint-et e rrjetit radio 5G: mbulimi, profili i linjës, slice-t, vonesa dhe kalkulatori i buxhetit të lidhjes.</summary>
public static class RadioEndpoints
{
    public sealed record LinkBudgetRequest(
        double DistanceM, double? FrequencyGhz, double? TxPowerDbm, double? AntennaGainDbi, double? BandwidthMhz,
        double? NoiseFigureDb, double? BsHeightM, double? UeHeightM, double? ExtraLossDb, int? Users);

    public static void MapRadioEndpoints(this IEndpointRouteBuilder app)
    {
        var radio = app.MapGroup("/api/radio");

        radio.MapGet("/cells", (RadioNetwork rn) => Results.Ok(new
        {
            source = rn.Source,
            band = "n78 (3.5 GHz)",
            sites = rn.Sites,
            model = new
            {
                pathLoss = "3GPP TR 38.901, UMa (LOS/NLOS i peshuar sipas probabilitetit LOS)",
                subcarrierSpacingKhz = RadioNetwork.ScsKhz,
                noiseFigureDb = RadioNetwork.NoiseFigureDb,
                noisePerReDbm = Math.Round(RadioNetwork.NoisePerReDbm, 1),
                neighbourLoad = RadioNetwork.NeighbourLoad,
                downlinkShare = RadioNetwork.DownlinkShare,
                handoverHysteresisDb = RadioNetwork.HandoverHysteresisDb,
                coverageThresholdDbm = RadioNetwork.CoverageThresholdDbm,
                goodThresholdDbm = RadioNetwork.GoodThresholdDbm,
                shadowingDb = RadioNetwork.ShadowSigmaDb,
                note = "Vlerësim për planifikim dhe demonstrim; nuk zëvendëson matjet në terren."
            }
        }));

        radio.MapGet("/coverage", (RadioNetwork rn, double? step, string? device, int? users) =>
        {
            var g = rn.CoverageGrid(Math.Clamp(step ?? 300, 150, 1000), RadioNetwork.ProfileOf(device), Math.Clamp(users ?? 20, 1, 500));
            return Results.Ok(new
            {
                device = RadioNetwork.ProfileOf(device).Name,
                stepM = Math.Clamp(step ?? 300, 150, 1000),
                bounds = new { south = g.South, west = g.West, north = g.North, east = g.East },
                cells = g.Cells
            });
        });

        radio.MapGet("/lines/{id}/profile", (string id, TransitNetwork net, RadioNetwork rn, string? device, int? users) =>
        {
            var snap = net.Current;
            if (!snap.Routes.TryGetValue(id, out var route)) return Results.NotFound();
            var ue = RadioNetwork.ProfileOf(device);
            var profile = rn.ProfileLine(route, ue, Math.Clamp(users ?? 20, 1, 500));
            return Results.Ok(new { lineId = id, lineNumber = snap.Lines[id].Number, device = ue.Name, profile.Summary, profile.Handovers, profile.Points });
        });

        // Përmbledhja për të gjitha linjat: mbulimi, sinjali, shpejtësia dhe handover-et (e peshuar sipas gjatësisë).
        radio.MapGet("/network-summary", (TransitNetwork net, RadioNetwork rn, string? device, int? users) =>
        {
            var snap = net.Current;
            var ue = RadioNetwork.ProfileOf(device);
            var u = Math.Clamp(users ?? 20, 1, 500);
            var lines = snap.Lines.Values.Select(l =>
            {
                var s = rn.ProfileLine(snap.Routes[l.Id], ue, u).Summary;
                return new { lineId = l.Id, number = l.Number, color = l.Color, summary = s };
            }).ToList();
            var totalKm = lines.Sum(x => x.summary.LengthKm);
            double W(Func<RadioSummary, double> f) => totalKm <= 0 ? 0 : Math.Round(lines.Sum(x => f(x.summary) * x.summary.LengthKm) / totalKm, 1);
            return Results.Ok(new
            {
                device = ue.Name,
                overall = new
                {
                    totalLengthKm = Math.Round(totalKm, 1),
                    coveragePct = W(s => s.CoveragePct),
                    goodPct = W(s => s.GoodPct),
                    avgRsrpDbm = W(s => s.AvgRsrpDbm),
                    avgSinrDb = W(s => s.AvgSinrDb),
                    avgPerUserMbps = W(s => s.AvgPerUserMbps),
                    handovers = lines.Sum(x => x.summary.Handovers),
                    handoversPerKm = totalKm <= 0 ? 0 : Math.Round(lines.Sum(x => x.summary.Handovers) / totalKm, 2)
                },
                lines
            });
        });

        // Gjendja live e autobusëve në rrjetin radio (qeliza shërbyese, RSRP, SINR) dhe numri i handover-eve.
        radio.MapGet("/buses", (FleetState fleet, RadioNetwork rn, string? device, int? users) =>
        {
            var ue = RadioNetwork.ProfileOf(device);
            var u = Math.Clamp(users ?? 20, 1, 500);
            var rows = fleet.All().Select(b =>
            {
                var s = rn.EvaluateBus(b.Snapshot.Id, b.Snapshot.Lat, b.Snapshot.Lng, ue, u);
                return new { busId = b.Snapshot.Id, line = b.Snapshot.LineNumber, cell = s.ServingCellId, s.RsrpDbm, s.SinrDb, s.PerUserMbps };
            }).ToList();
            return Results.Ok(new { device = ue.Name, handoversSinceStart = rn.LiveHandovers, buses = rows });
        });

        radio.MapGet("/slices", () => Results.Ok(new
        {
            slices = RadioCatalog.Slices,
            services = RadioCatalog.Services,
            note = "SST dhe 5QI sipas 3GPP TS 23.501 (tab. 5.7.4-1); synimet sipas ITU-R M.2083 / IMT-2020."
        }));

        // Krahasimi i vonesës RTT për 4 arkitektura dhe kontrolli sipas kërkesës së çdo shërbimi (RTT ≤ 2 × PDB).
        radio.MapGet("/latency", (double? cloudMs) =>
        {
            var cloud = Math.Clamp(cloudMs ?? 30, 5, 150);
            var archs = RadioCatalog.Architectures(cloud);
            var services = RadioCatalog.Services.Select(s => new
            {
                s.Id, s.Name, s.PdbMs, requiredRttMs = s.PdbMs * 2,
                meets = archs.ToDictionary(a => a.Id, a => a.TotalMs <= s.PdbMs * 2)
            });
            return Results.Ok(new
            {
                cloudRttMs = cloud,
                architectures = archs.Select(a => new { a.Id, a.Name, a.Description, a.RadioMs, a.TransportMs, a.InternetMs, a.ProcessingMs, totalRttMs = a.TotalMs }),
                services,
                note = "Vlera të modeluara sipas literaturës (jo matje). Kërkesa për shërbim: RTT ≤ 2 × buxheti i vonesës së paketës (PDB)."
            });
        });

        radio.MapPost("/link-budget", (LinkBudgetRequest r) =>
        {
            var errors = new List<string>();
            if (r.DistanceM is < 10 or > 5000) errors.Add("Distanca duhet të jetë 10–5000 m.");
            var f = r.FrequencyGhz ?? 3.5; if (f is < 0.5 or > 6) errors.Add("Frekuenca duhet të jetë 0.5–6 GHz (modeli UMa).");
            var bw = r.BandwidthMhz ?? 100; if (bw is < 5 or > 100) errors.Add("Gjerësia e bandës duhet të jetë 5–100 MHz.");
            var tx = r.TxPowerDbm ?? 53; if (tx is < 20 or > 66) errors.Add("Fuqia duhet të jetë 20–66 dBm.");
            var hb = r.BsHeightM ?? 25; if (hb is < 10 or > 60) errors.Add("Lartësia e antenës bazë duhet të jetë 10–60 m.");
            var hu = r.UeHeightM ?? 1.5; if (hu is < 1.5 or > 22.5) errors.Add("Lartësia e pajisjes duhet të jetë 1.5–22.5 m.");
            if (errors.Count > 0) return Results.BadRequest(new { error = string.Join(" ", errors) });

            return Results.Ok(RadioNetwork.LinkBudget(r.DistanceM, f, tx, r.AntennaGainDbi ?? 15, bw,
                r.NoiseFigureDb ?? RadioNetwork.NoiseFigureDb, hb, hu, r.ExtraLossDb ?? 0, Math.Clamp(r.Users ?? 20, 1, 500)));
        });
    }
}
