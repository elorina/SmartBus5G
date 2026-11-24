using SmartBus.Api.Data;

namespace SmartBus.Api.Services;

public sealed record PerfMetrics(
    int Samples,
    int Failed,
    double ErrorRatePct,
    double AvgClientLatencyMs,
    double AvgServerMs,
    double AvgRenderMs,
    double AvgNetworkLatencyMs,
    double MedianNetworkLatencyMs,
    double P95NetworkLatencyMs,
    double StdDevNetworkLatencyMs,
    double VarianceNetworkLatencyMs2,
    double JitterMs,
    double AvgResponseBytes,
    double ThroughputKbps);

public static class PerfStats
{
    public static PerfMetrics Compute(IReadOnlyCollection<PerfSample> all)
    {
        var ok = all.Where(s => s.Success).OrderBy(s => s.Timestamp).ThenBy(s => s.Seq).ToList();
        var failed = all.Count - ok.Count;
        if (ok.Count == 0)
            return new PerfMetrics(all.Count, failed, all.Count == 0 ? 0 : 100, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

        var net = ok.Select(s => s.NetworkLatencyMs).ToList();
        var mean = net.Average();
        var variance = net.Sum(x => (x - mean) * (x - mean)) / net.Count;

        // Jitter: mesatarja e ndryshimeve absolute ndërmjet matjeve të njëpasnjëshme (sipas RFC 3550).
        var jitter = net.Count < 2 ? 0 : net.Zip(net.Skip(1), (a, b) => Math.Abs(b - a)).Average();

        var totalBytes = ok.Sum(s => (double)s.ResponseBytes);
        var totalSeconds = ok.Sum(s => s.ClientLatencyMs) / 1000.0;
        var throughputKbps = totalSeconds <= 0 ? 0 : totalBytes * 8 / totalSeconds / 1000.0;

        return new PerfMetrics(
            all.Count,
            failed,
            R(100.0 * failed / all.Count),
            R(ok.Average(s => s.ClientLatencyMs)),
            R(ok.Average(s => s.ServerProcessingMs)),
            R(ok.Average(s => s.RenderMs)),
            R(mean),
            R(Percentile(net, 50)),
            R(Percentile(net, 95)),
            R(Math.Sqrt(variance)),
            R(variance),
            R(jitter),
            R(ok.Average(s => (double)s.ResponseBytes)),
            R(throughputKbps));
    }

    public sealed record HistogramBin(double FromMs, double ToMs, int Count4G, int Count5G, double Pct4G, double Pct5G);
    public sealed record HistogramResult(double BinWidthMs, int Samples4G, int Samples5G, IReadOnlyList<HistogramBin> Bins);

    /// <summary>
    /// Histogramë e vonesës së rrjetit për 4G dhe 5G me kosha të përbashkëta (gjerësi e rrumbullakuar),
    /// që dy shpërndarjet të krahasohen drejtpërdrejt. Pct* janë përqindje e mostrave të secilës etiketë.
    /// </summary>
    public static HistogramResult Histogram(IReadOnlyList<double> values4G, IReadOnlyList<double> values5G, int bins = 20)
    {
        bins = Math.Clamp(bins, 2, 100);
        var max = Math.Max(values4G.Count > 0 ? values4G.Max() : 0, values5G.Count > 0 ? values5G.Max() : 0);
        if (max <= 0)
            return new HistogramResult(1, values4G.Count, values5G.Count, []);

        // Gjerësia e koshit: shumëfish i 0.5 ms (ose 1 ms+), që kufijtë të lexohen lehtë.
        var raw = max / bins;
        var width = raw <= 1 ? Math.Ceiling(raw * 2) / 2 : Math.Ceiling(raw);
        width = Math.Max(width, 0.5);
        var count = Math.Max(1, (int)Math.Ceiling(max / width));
        if (max / width == Math.Floor(max / width)) count++; // vlera maksimale futet në koshin e fundit

        var c4 = new int[count];
        var c5 = new int[count];
        foreach (var v in values4G) c4[Math.Min(count - 1, (int)(v / width))]++;
        foreach (var v in values5G) c5[Math.Min(count - 1, (int)(v / width))]++;

        var result = new List<HistogramBin>(count);
        for (var i = 0; i < count; i++)
            result.Add(new HistogramBin(
                Math.Round(i * width, 2), Math.Round((i + 1) * width, 2), c4[i], c5[i],
                values4G.Count == 0 ? 0 : Math.Round(100.0 * c4[i] / values4G.Count, 1),
                values5G.Count == 0 ? 0 : Math.Round(100.0 * c5[i] / values5G.Count, 1)));
        return new HistogramResult(width, values4G.Count, values5G.Count, result);
    }

    public static double Percentile(IReadOnlyList<double> values, double p)
    {
        if (values.Count == 0) return 0;
        var sorted = values.OrderBy(v => v).ToArray();
        var rank = p / 100.0 * (sorted.Length - 1);
        var lo = (int)Math.Floor(rank);
        var hi = (int)Math.Ceiling(rank);
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (rank - lo);
    }

    /// <summary>Përmirësimi në % i <paramref name="better"/> ndaj <paramref name="baseline"/> (pozitiv = më mirë).</summary>
    public static double? Improvement(double baseline, double better, bool higherIsBetter = false)
    {
        if (baseline == 0) return null;
        var pct = higherIsBetter ? (better - baseline) / baseline : (baseline - better) / baseline;
        return R(pct * 100);
    }

    private static double R(double v) => Math.Round(v, 2);
}
