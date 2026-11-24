using SmartBus.Api.Data;
using SmartBus.Api.Services;

namespace SmartBus.Api.Tests;

public class PerfStatsTests
{
    private static PerfSample S(int seq, double net, bool ok = true, int bytes = 1000) => new()
    {
        Seq = seq,
        Timestamp = DateTimeOffset.UnixEpoch.AddSeconds(seq),
        ClientLatencyMs = net + 1,
        ServerProcessingMs = 1,
        NetworkLatencyMs = net,
        ResponseBytes = bytes,
        Success = ok
    };

    [Fact]
    public void Percentile_interpolates_between_values()
    {
        double[] v = [10, 20, 30, 40, 50];
        Assert.Equal(30, PerfStats.Percentile(v, 50));
        Assert.Equal(10, PerfStats.Percentile(v, 0));
        Assert.Equal(50, PerfStats.Percentile(v, 100));
        Assert.Equal(48, PerfStats.Percentile(v, 95), 6);
    }

    [Fact]
    public void Compute_returns_mean_stddev_jitter_and_error_rate()
    {
        var m = PerfStats.Compute([S(1, 10), S(2, 20), S(3, 30), S(4, 0, ok: false)]);

        Assert.Equal(4, m.Samples);
        Assert.Equal(1, m.Failed);
        Assert.Equal(25, m.ErrorRatePct);
        Assert.Equal(20, m.AvgNetworkLatencyMs);
        Assert.Equal(20, m.MedianNetworkLatencyMs);
        Assert.Equal(10, m.JitterMs);               // |20-10| i |30-20|
        Assert.Equal(66.67, m.VarianceNetworkLatencyMs2); // popullata: (100+0+100)/3
        Assert.Equal(8.16, m.StdDevNetworkLatencyMs);
    }

    [Fact]
    public void Compute_with_no_successful_samples_reports_full_error_rate()
    {
        var m = PerfStats.Compute([S(1, 0, ok: false)]);
        Assert.Equal(100, m.ErrorRatePct);
        Assert.Equal(0, m.AvgNetworkLatencyMs);
    }

    [Fact]
    public void Compute_throughput_is_bits_per_second_over_request_time()
    {
        // 2 mostra x 1000 B = 16000 bit për 0.022 s (11 ms + 11 ms) ≈ 727 kbps
        var m = PerfStats.Compute([S(1, 10), S(2, 10)]);
        Assert.Equal(727.27, m.ThroughputKbps);
    }

    [Fact]
    public void Improvement_is_positive_when_better_and_null_for_zero_baseline()
    {
        Assert.Equal(78.18, PerfStats.Improvement(55, 12));
        Assert.Equal(100, PerfStats.Improvement(100, 200, higherIsBetter: true));
        Assert.Null(PerfStats.Improvement(0, 5));
    }

    [Fact]
    public void Histogram_uses_shared_bins_and_counts_every_sample()
    {
        double[] g4 = [50, 55, 58, 60, 90];
        double[] g5 = [10, 12, 13, 14];
        var h = PerfStats.Histogram(g4, g5, bins: 10);

        Assert.Equal(5, h.Samples4G);
        Assert.Equal(4, h.Samples5G);
        Assert.Equal(g4.Length, h.Bins.Sum(b => b.Count4G));
        Assert.Equal(g5.Length, h.Bins.Sum(b => b.Count5G));
        Assert.Equal(100, h.Bins.Sum(b => b.Pct4G), 0);
        Assert.Equal(100, h.Bins.Sum(b => b.Pct5G), 0);

        // 5G (≈12 ms) bie në kosha më të hershëm se 4G (≈55 ms).
        var first5G = h.Bins.First(b => b.Count5G > 0).FromMs;
        var first4G = h.Bins.First(b => b.Count4G > 0).FromMs;
        Assert.True(first5G < first4G);

        // Kosha janë të njëpasnjëshëm dhe me gjerësi të njëjtë.
        foreach (var b in h.Bins) Assert.Equal(h.BinWidthMs, b.ToMs - b.FromMs, 6);
    }

    [Fact]
    public void Histogram_places_the_maximum_value_in_the_last_bin()
    {
        var h = PerfStats.Histogram([10, 20], [], bins: 2);
        Assert.Equal(2, h.Bins.Sum(b => b.Count4G));
        Assert.True(h.Bins[^1].Count4G >= 1);
        Assert.All(h.Bins, b => Assert.Equal(0, b.Pct5G));
    }

    [Fact]
    public void Histogram_without_data_has_no_bins()
    {
        var h = PerfStats.Histogram([], []);
        Assert.Empty(h.Bins);
    }
}
