using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using SmartBus.Api.Data;

namespace SmartBus.Api.Services;

/// <summary>Stacion bazë 5G (gNodeB): vendndodhje e propozuar dhe parametrat radio.</summary>
public sealed record GnbSite(
    string Id, string Name, double Lat, double Lng,
    double HeightM, double TxPowerDbm, double AntennaGainDbi, double FrequencyGhz, double BandwidthMhz);

/// <summary>Pajisja përfundimtare: OBU me antenë në çati të autobusit, ose telefon brenda autobusit.</summary>
public sealed record UeProfile(string Name, double HeightM, double ExtraLossDb);

public sealed record RadioSample(
    double Lat, double Lng, string ServingCellId, double RsrpDbm, double SinrDb, int Layers, double PeakMbps, double PerUserMbps);

public sealed record RadioProfilePoint(double DistanceM, double Lat, double Lng, string CellId, double RsrpDbm, double SinrDb, double PerUserMbps);
public sealed record RadioHandover(double DistanceM, string From, string To);
public sealed record RadioSummary(
    double CoveragePct, double GoodPct, double AvgRsrpDbm, double MinRsrpDbm, double AvgSinrDb,
    double AvgPerUserMbps, double MinPerUserMbps, int Handovers, double HandoversPerKm, double LengthKm);
public sealed record RadioProfile(IReadOnlyList<RadioProfilePoint> Points, IReadOnlyList<RadioHandover> Handovers, RadioSummary Summary);

public sealed record LinkBudgetResult(
    double DistanceM, double PathLossDb, double RsrpDbm, double NoiseDbm, double SnrDb,
    double SpectralEfficiency, int Layers, double PeakMbps, double PerUserMbps, string Quality);

/// <summary>
/// Model i thjeshtuar i rrjetit radio 5G NR (banda n78, 3.5 GHz) për planifikim dhe demonstrim:
/// humbja e rrugës sipas 3GPP TR 38.901 (UMa), RSRP, SINR, ndërrimi i qelizës (handover, ngjarja A3)
/// dhe kapaciteti i vlerësuar. Nuk zëvendëson planifikimin real me mjete si Atoll ose matje në terren.
/// </summary>
public sealed class RadioNetwork
{
    public const double ScsKhz = 30;                    // largësia e nënbartësve (numerologjia µ=1)
    public const double NoiseFigureDb = 7;              // figura e zhurmës së pajisjes
    public const double NeighbourLoad = 0.5;            // ngarkesa mesatare e qelizave fqinje (ndërhyrja)
    public const double DownlinkShare = 0.74;           // pjesa e kohës për downlink në TDD (DDDSU)
    public const double HandoverHysteresisDb = 3;       // ngjarja A3: fqinji duhet të jetë 3 dB më i fortë
    public const double CoverageThresholdDbm = -110;    // RSRP minimale për shërbim të pranueshëm
    public const double GoodThresholdDbm = -100;        // RSRP e mirë
    public const double OutOfServiceDbm = -120;
    public const double ShadowSigmaDb = 4;              // amplituda e hijezimit pseudo-të rastësishëm (deterministik)
    public const double MaxSpectralEfficiency = 7.4;    // kufiri për 256-QAM
    public const double ImplementationLoss = 0.75;      // humbje praktike ndaj kufirit të Shannon-it

    public static readonly UeProfile Obu = new("obu", 3.0, 0);     // antenë e jashtme në çati
    public static readonly UeProfile Phone = new("phone", 1.5, 9); // telefon brenda mjetit (humbje penetrimi ≈ 9 dB)
    public static UeProfile ProfileOf(string? name) => string.Equals(name, "phone", StringComparison.OrdinalIgnoreCase) ? Phone : Obu;

    /// <summary>Zhurma për një element burimi (RE): −174 dBm/Hz + 10·log10(SCS) + NF.</summary>
    public static double NoisePerReDbm => -174 + 10 * Math.Log10(ScsKhz * 1000) + NoiseFigureDb;

    public IReadOnlyList<GnbSite> Sites { get; }
    /// <summary>"database" ose "built-in".</summary>
    public string Source { get; }

    private readonly ConcurrentDictionary<string, string> _serving = new();
    private long _liveHandovers;
    public long LiveHandovers => Interlocked.Read(ref _liveHandovers);

    private static readonly GnbSite[] BuiltIn =
    [
        new("G01", "gNB Qendra", 42.6600, 21.1630, 25, 53, 15, 3.5, 100),
        new("G02", "gNB Kalabria", 42.6450, 21.1480, 25, 53, 15, 3.5, 100),
        new("G03", "gNB Dardania", 42.6540, 21.1520, 25, 53, 15, 3.5, 100),
        new("G04", "gNB Mati 1", 42.6530, 21.1810, 25, 53, 15, 3.5, 100),
        new("G05", "gNB Gërmia", 42.6700, 21.1960, 25, 53, 15, 3.5, 100),
        new("G06", "gNB Veternik", 42.6380, 21.1500, 25, 53, 15, 3.5, 100),
        new("G07", "gNB Hajvali", 42.6190, 21.1790, 25, 53, 15, 3.5, 100),
        new("G08", "gNB Kodra e Trimave", 42.6700, 21.1720, 25, 53, 15, 3.5, 100),
    ];

    public RadioNetwork(IServiceScopeFactory scopes, ILogger<RadioNetwork> log)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var rows = db.GnbSites.AsNoTracking().OrderBy(s => s.Id).ToList();
            if (rows.Count == 0) throw new InvalidOperationException("Tabela GnbSites është bosh.");
            Sites = rows.Select(r => new GnbSite(r.Id, r.Name, (double)r.Lat, (double)r.Lng, r.HeightM, r.TxPowerDbm,
                r.AntennaGainDbi, r.FrequencyGhz, r.BandwidthMhz)).ToList();
            Source = "database";
            log.LogInformation("Rrjeti radio 5G u ngarkua nga SQL Server: {N} gNodeB.", Sites.Count);
        }
        catch (Exception ex)
        {
            log.LogWarning("gNodeB nuk u ngarkuan nga baza ({Reason}). Po përdoren vendndodhjet e brendshme. Ekzekutoni database/05_RadioNetwork.sql.", ex.Message);
            Sites = BuiltIn;
            Source = "built-in";
        }
    }

    // ---------- Modeli i përhapjes ----------

    /// <summary>Humbja e rrugës (dB) sipas 3GPP TR 38.901, skenari UMa, e peshuar sipas probabilitetit LOS.</summary>
    public static double PathLossDb(double d2D, double hBs, double hUt, double fGhz)
    {
        d2D = Math.Max(d2D, 10);
        var dh = hBs - hUt;
        var d3D = Math.Sqrt(d2D * d2D + dh * dh);
        var fc = 20 * Math.Log10(fGhz);
        var dBp = 4 * Math.Max(hBs - 1, 0.1) * Math.Max(hUt - 1, 0.1) * fGhz * 1e9 / 3e8; // pika e thyerjes (lartësi efektive)

        var plLos = d2D <= dBp
            ? 28 + 22 * Math.Log10(d3D) + fc
            : 28 + 40 * Math.Log10(d3D) + fc - 9 * Math.Log10(dBp * dBp + dh * dh);
        var plNlosPrime = 13.54 + 39.08 * Math.Log10(d3D) + fc - 0.6 * (hUt - 1.5);
        var plNlos = Math.Max(plLos, plNlosPrime);
        var pLos = d2D <= 18 ? 1 : 18 / d2D + Math.Exp(-d2D / 63.0) * (1 - 18 / d2D);
        return pLos * plLos + (1 - pLos) * plNlos;
    }

    /// <summary>Numri i nënbartësve për gjerësi bande (PRB ≈ 2.73 për MHz me SCS 30 kHz, 12 nënbartës për PRB).</summary>
    public static double Subcarriers(double bandwidthMhz) => Math.Round(bandwidthMhz * 2.73) * 12;

    /// <summary>Fuqia për element burimi (dBm) e një qelize në pikën e dhënë, përfshirë hijezimin pseudo-të rastësishëm.</summary>
    public static double Rsrp(GnbSite s, int salt, double lat, double lng, UeProfile ue)
    {
        var d = Geo.Haversine(s.Lat, s.Lng, lat, lng);
        var pl = PathLossDb(d, s.HeightM, ue.HeightM, s.FrequencyGhz);
        var shadow = ShadowSigmaDb * Math.Sin(lat * 12000 + salt * 1.3) * Math.Cos(lng * 9000 - salt * 0.7);
        var perRe = s.TxPowerDbm - 10 * Math.Log10(Subcarriers(s.BandwidthMhz));
        // Diapazoni i raportimit të SS-RSRP në NR është −156…−31 dBm.
        return Math.Clamp(perRe + s.AntennaGainDbi - pl - ue.ExtraLossDb + shadow, -156, -31);
    }

    public static (int Layers, double PeakMbps, double PerUserMbps, double Efficiency) Capacity(double rsrpDbm, double sinrDb, double bandwidthMhz, int users)
    {
        if (rsrpDbm < OutOfServiceDbm) return (0, 0, 0, 0);
        var eff = Math.Min(MaxSpectralEfficiency, ImplementationLoss * Math.Log2(1 + Math.Pow(10, sinrDb / 10)));
        var layers = sinrDb >= 20 ? 4 : sinrDb >= 10 ? 2 : 1;
        var peak = bandwidthMhz * eff * layers * DownlinkShare;
        return (layers, peak, peak / Math.Max(1, users), eff);
    }

    /// <summary>Vlerëson sinjalin në një pikë. Nëse jepet qelizës aktuale, zbatohet histereza e handover-it (A3).</summary>
    public RadioSample Evaluate(double lat, double lng, UeProfile ue, int users, string? currentCellId = null)
    {
        var r = new double[Sites.Count];
        var best = 0;
        for (var i = 0; i < Sites.Count; i++)
        {
            r[i] = Rsrp(Sites[i], i, lat, lng, ue);
            if (r[i] > r[best]) best = i;
        }
        var serving = best;
        if (currentCellId is not null)
        {
            var ci = -1;
            for (var i = 0; i < Sites.Count; i++) if (Sites[i].Id == currentCellId) { ci = i; break; }
            if (ci >= 0 && r[ci] + HandoverHysteresisDb >= r[best]) serving = ci;
        }

        double interferenceMw = 0;
        for (var j = 0; j < r.Length; j++)
            if (j != serving) interferenceMw += Math.Pow(10, r[j] / 10) * NeighbourLoad;
        var noiseMw = Math.Pow(10, NoisePerReDbm / 10);
        var sinr = Math.Clamp(r[serving] - 10 * Math.Log10(interferenceMw + noiseMw), -10, 35);

        var cap = Capacity(r[serving], sinr, Sites[serving].BandwidthMhz, users);
        return new RadioSample(lat, lng, Sites[serving].Id, Math.Round(r[serving], 1), Math.Round(sinr, 1), cap.Layers,
            Math.Round(cap.PeakMbps, 1), Math.Round(cap.PerUserMbps, 1));
    }

    /// <summary>Përditëson qelizën aktuale të një autobusi (për handover live) dhe kthen vlerësimin.</summary>
    public RadioSample EvaluateBus(string busId, double lat, double lng, UeProfile ue, int users)
    {
        _serving.TryGetValue(busId, out var current);
        var s = Evaluate(lat, lng, ue, users, current);
        if (current is not null && current != s.ServingCellId) Interlocked.Increment(ref _liveHandovers);
        _serving[busId] = s.ServingCellId;
        return s;
    }

    // ---------- Pamje të gatshme për API ----------

    /// <summary>Profili i sinjalit përgjatë një linje (drejtimi 0), me handover-et.</summary>
    public RadioProfile ProfileLine(RouteGeometry route, UeProfile ue, int users, double stepM = 50)
    {
        var points = new List<RadioProfilePoint>();
        var handovers = new List<RadioHandover>();
        string? current = null;
        for (var s = 0.0; ; s += stepM)
        {
            var d = Math.Min(s, route.Length);
            var (lat, lng, _) = route.At(d);
            var e = Evaluate(lat, lng, ue, users, current);
            if (current is not null && current != e.ServingCellId) handovers.Add(new RadioHandover(Math.Round(d), current, e.ServingCellId));
            current = e.ServingCellId;
            points.Add(new RadioProfilePoint(Math.Round(d), lat, lng, e.ServingCellId, e.RsrpDbm, e.SinrDb, e.PerUserMbps));
            if (d >= route.Length) break;
        }

        var n = points.Count;
        var km = route.Length / 1000.0;
        var summary = new RadioSummary(
            CoveragePct: Math.Round(100.0 * points.Count(p => p.RsrpDbm >= CoverageThresholdDbm) / n, 1),
            GoodPct: Math.Round(100.0 * points.Count(p => p.RsrpDbm >= GoodThresholdDbm) / n, 1),
            AvgRsrpDbm: Math.Round(points.Average(p => p.RsrpDbm), 1),
            MinRsrpDbm: points.Min(p => p.RsrpDbm),
            AvgSinrDb: Math.Round(points.Average(p => p.SinrDb), 1),
            AvgPerUserMbps: Math.Round(points.Average(p => p.PerUserMbps), 1),
            MinPerUserMbps: points.Min(p => p.PerUserMbps),
            Handovers: handovers.Count,
            HandoversPerKm: km > 0 ? Math.Round(handovers.Count / km, 2) : 0,
            LengthKm: Math.Round(km, 2));
        return new RadioProfile(points, handovers, summary);
    }

    /// <summary>Rrjeta (grid) e mbulimit mbi qytet: [lat, lng, rsrp, sinr, indeksi i qelizës].</summary>
    public (double[][] Cells, double South, double West, double North, double East) CoverageGrid(double stepM, UeProfile ue, int users)
    {
        var margin = 800.0;
        var lat0 = Sites.Average(s => s.Lat);
        var dLat = stepM / 111_320.0;
        var dLng = stepM / (111_320.0 * Math.Cos(Geo.ToRad(lat0)));
        var south = Sites.Min(s => s.Lat) - margin / 111_320.0;
        var north = Sites.Max(s => s.Lat) + margin / 111_320.0;
        var west = Sites.Min(s => s.Lng) - margin / (111_320.0 * Math.Cos(Geo.ToRad(lat0)));
        var east = Sites.Max(s => s.Lng) + margin / (111_320.0 * Math.Cos(Geo.ToRad(lat0)));

        var index = Sites.Select((s, i) => (s.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var cells = new List<double[]>();
        for (var lat = south; lat <= north; lat += dLat)
            for (var lng = west; lng <= east; lng += dLng)
            {
                var e = Evaluate(lat, lng, ue, users);
                cells.Add([Math.Round(lat, 5), Math.Round(lng, 5), e.RsrpDbm, e.SinrDb, index[e.ServingCellId]]);
            }
        return (cells.ToArray(), south, west, north, east);
    }

    /// <summary>Llogaritje e drejtpërdrejtë e buxhetit të lidhjes për një qelizë dhe një distancë (pa ndërhyrje).</summary>
    public static LinkBudgetResult LinkBudget(
        double distanceM, double frequencyGhz, double txPowerDbm, double antennaGainDbi, double bandwidthMhz,
        double noiseFigureDb, double hBsM, double hUtM, double extraLossDb, int users)
    {
        var pl = PathLossDb(distanceM, hBsM, hUtM, frequencyGhz);
        var perRe = txPowerDbm - 10 * Math.Log10(Subcarriers(bandwidthMhz));
        var rsrp = perRe + antennaGainDbi - pl - extraLossDb;
        var noise = -174 + 10 * Math.Log10(ScsKhz * 1000) + noiseFigureDb;
        var snr = Math.Clamp(rsrp - noise, -10, 35);
        var cap = Capacity(rsrp, snr, bandwidthMhz, users);
        var quality = rsrp >= -85 ? "Shkëlqyer" : rsrp >= GoodThresholdDbm ? "Mirë" : rsrp >= CoverageThresholdDbm ? "Mjaftueshëm" : "Pa mbulim të besueshëm";
        return new LinkBudgetResult(Math.Round(Math.Max(distanceM, 10)), Math.Round(pl, 1), Math.Round(rsrp, 1), Math.Round(noise, 1),
            Math.Round(snr, 1), Math.Round(cap.Efficiency, 2), cap.Layers, Math.Round(cap.PeakMbps, 1), Math.Round(cap.PerUserMbps, 1), quality);
    }
}

/// <summary>Katalogu i slice-ve, shërbimeve dhe arkitekturave të vonesës (vlera të modeluara sipas literaturës).</summary>
public static class RadioCatalog
{
    public sealed record SliceInfo(string Id, string Name, int Sst, string Goal, string ItuTarget, string Use);
    public sealed record ServiceInfo(string Id, string Name, string SliceId, int Sst, int FiveQi, string QosType, int PdbMs, double RateKbps, string Direction);
    public sealed record LatencyArch(string Id, string Name, string Description, double RadioMs, double TransportMs, double InternetMs, double ProcessingMs)
    {
        public double TotalMs => Math.Round(RadioMs + TransportMs + InternetMs + ProcessingMs, 1);
    }

    public static readonly SliceInfo[] Slices =
    [
        new("embb", "eMBB – brezi i gjerë i përmirësuar", 1, "Shpejtësi të larta dhe kapacitet",
            "Shpejtësi maksimale 20 Gbit/s (DL) sipas ITU IMT-2020", "Aplikacioni i udhëtarit, video e kamerave"),
        new("urllc", "URLLC – vonesë shumë e ulët dhe besueshmëri e lartë", 2, "Reagim i menjëhershëm dhe lidhje e besueshme",
            "Vonesë 1 ms në planin e përdoruesit sipas ITU IMT-2020", "Prioriteti në semafor, paralajmërim kolizioni"),
        new("mmtc", "mMTC / MIoT – pajisje të shumta IoT", 3, "Shumë pajisje me mesazhe të vogla",
            "Deri në 1 milion pajisje për km² sipas ITU IMT-2020", "Telemetria GPS dhe numërimi i pasagjerëve (APC)"),
    ];

    public static readonly ServiceInfo[] Services =
    [
        new("passenger-app", "Aplikacioni i udhëtarit (hartë, ETA)", "embb", 1, 9, "Non-GBR (parazgjedhje)", 300, 150, "DL"),
        new("cctv", "Video e kamerave në autobus (4 kamera × 2 Mbit/s)", "embb", 1, 4, "GBR – video jo-bisedore", 300, 8000, "UL"),
        new("telemetry", "Telemetria GPS dhe APC (1 mesazh/s)", "mmtc", 3, 9, "Non-GBR (parazgjedhje)", 300, 2, "UL"),
        new("tsp", "Prioriteti në semafor dhe sinjalizimi (ITS)", "urllc", 2, 84, "GBR kritik ndaj vonesës – ITS", 30, 100, "UL+DL"),
        new("v2x", "Paralajmërim për shmangien e kolizionit (V2X)", "urllc", 2, 86, "GBR kritik ndaj vonesës – V2X", 5, 50, "UL+DL"),
    ];

    /// <summary>Arkitekturat e krahasuara; vonesa RTT = radio + transport + interneti drejt cloud-it + përpunimi.</summary>
    public static LatencyArch[] Architectures(double cloudRttMs) =>
    [
        new("4g-cloud", "4G (LTE) + cloud", "Qasje radio LTE, bërthamë EPC dhe server në cloud larg qytetit", 22, 8, cloudRttMs, 5),
        new("5g-cloud", "5G SA (eMBB) + cloud", "Qasje radio 5G NR, por trafiku shkon deri te cloud-i", 9, 4, cloudRttMs, 5),
        new("5g-mec", "5G SA (eMBB) + MEC", "UPF lokal (local breakout) dhe përpunim në skaj", 9, 1, 0, 3),
        new("5g-urllc-mec", "5G SA (URLLC) + MEC", "Mini-slot, leje e konfiguruar dhe përpunim në skaj", 2.5, 0.5, 0, 1),
    ];
}
