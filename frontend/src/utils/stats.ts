import type { PerfMetrics, PerfSample } from '../api/types';

export function percentile(values: number[], p: number): number {
  if (values.length === 0) return 0;
  const s = [...values].sort((a, b) => a - b);
  const rank = (p / 100) * (s.length - 1);
  const lo = Math.floor(rank);
  const hi = Math.ceil(rank);
  return s[lo] + (s[hi] - s[lo]) * (rank - lo);
}

/** E njëjta llogaritje si në backend (PerfStats.cs) – për shfaqje live gjatë testit. */
export function computeMetrics(all: PerfSample[]): PerfMetrics {
  const ok = all.filter((s) => s.success);
  const failed = all.length - ok.length;
  if (ok.length === 0) {
    return {
      samples: all.length, failed, errorRatePct: all.length ? 100 : 0,
      avgClientLatencyMs: 0, avgServerMs: 0, avgRenderMs: 0, avgNetworkLatencyMs: 0,
      medianNetworkLatencyMs: 0, p95NetworkLatencyMs: 0, stdDevNetworkLatencyMs: 0, varianceNetworkLatencyMs2: 0,
      jitterMs: 0, avgResponseBytes: 0, throughputKbps: 0,
    };
  }
  const avg = (xs: number[]) => xs.reduce((a, b) => a + b, 0) / xs.length;
  const net = ok.map((s) => Math.max(0, s.clientLatencyMs - s.serverProcessingMs));
  const mean = avg(net);
  const variance = net.reduce((a, x) => a + (x - mean) ** 2, 0) / net.length;
  let jitter = 0;
  if (net.length > 1) {
    let sum = 0;
    for (let i = 1; i < net.length; i++) sum += Math.abs(net[i] - net[i - 1]);
    jitter = sum / (net.length - 1);
  }
  const totalBytes = ok.reduce((a, s) => a + s.responseBytes, 0);
  const totalSec = ok.reduce((a, s) => a + s.clientLatencyMs, 0) / 1000;
  return {
    samples: all.length,
    failed,
    errorRatePct: (100 * failed) / all.length,
    avgClientLatencyMs: avg(ok.map((s) => s.clientLatencyMs)),
    avgServerMs: avg(ok.map((s) => s.serverProcessingMs)),
    avgRenderMs: avg(ok.map((s) => s.renderMs)),
    avgNetworkLatencyMs: mean,
    medianNetworkLatencyMs: percentile(net, 50),
    p95NetworkLatencyMs: percentile(net, 95),
    stdDevNetworkLatencyMs: Math.sqrt(variance),
    varianceNetworkLatencyMs2: variance,
    jitterMs: jitter,
    avgResponseBytes: avg(ok.map((s) => s.responseBytes)),
    throughputKbps: totalSec > 0 ? (totalBytes * 8) / totalSec / 1000 : 0,
  };
}
