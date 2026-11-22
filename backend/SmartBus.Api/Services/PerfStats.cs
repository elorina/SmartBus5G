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
