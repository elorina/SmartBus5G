export type BusStatus = 'on-time' | 'delayed' | 'traffic-jam';
export type NetMode = 'real' | '5G' | '4G';

export interface Station {
  id: string;
  name: string;
  lat: number;
  lng: number;
}

export interface BusLine {
  id: string;
  number: string;
  from: string;
  to: string;
  color: string;
  frequencyMinutes: number;
  plannedSpeedKmh: number;
  capacity: number;
  stationIds: string[];
  lengthKm: number;
  plannedTripMinutes: number;
  path: [number, number][];
}

export interface NetworkData {
  stations: Station[];
  lines: BusLine[];
}

export interface Bus {
  id: string;
  lineId: string;
  lineNumber: string;
  direction: number;
  destination: string;
  lat: number;
  lng: number;
  speedKmh: number;
  avgSpeedKmh: number;
  heading: number;
  passengers: number;
  capacity: number;
  occupancyPct: number;
  delaySeconds: number;
  status: BusStatus;
  nextStationId: string | null;
  nextStationName: string | null;
  nextStationEtaSeconds: number | null;
  progressPct: number;
  lastUpdated: string;
  simulated: boolean;
}

export interface Arrival {
  busId: string;
  lineId: string;
  lineNumber: string;
  lineColor: string;
  destination: string;
  etaSeconds: number;
  scheduledArrival: string;
  estimatedArrival: string;
  delaySeconds: number;
  status: BusStatus;
  occupancyPct: number;
  distanceMeters: number;
}

export interface BusAlert {
  id: number;
  busId: string;
  lineId: string;
  lineNumber: string;
  from: BusStatus;
  to: BusStatus;
  delaySeconds: number;
  message: string;
  timestamp: string;
}

export interface LineSchedule {
  lineId: string;
  number: string;
  direction: number;
  from: string;
  to: string;
  frequencyMinutes: number;
  plannedTripMinutes: number;
  departures: string[];
  next: string[];
}

export interface LineStats {
  lineId: string;
  number: string;
  color: string;
  name: string;
  activeBuses: number;
  avgDelaySeconds: number;
  maxDelaySeconds: number;
  avgOccupancyPct: number;
  boardingsToday: number;
  onTime: number;
  delayed: number;
  trafficJam: number;
}

export interface AnalyticsSummary {
  activeBuses: number;
  avgDelaySeconds: number;
  onTimePct: number;
  avgOccupancyPct: number;
  boardingsToday: number;
  statusDistribution: Record<BusStatus, number>;
  lines: LineStats[];
  generatedAt: string;
}

export interface TrendPoint {
  time: string;
  activeBuses: number;
  avgDelaySeconds: number;
  onTimePct: number;
  avgOccupancyPct: number;
}

export interface PerfMetrics {
  samples: number;
  failed: number;
  errorRatePct: number;
  avgClientLatencyMs: number;
  avgServerMs: number;
  avgRenderMs: number;
  avgNetworkLatencyMs: number;
  medianNetworkLatencyMs: number;
  p95NetworkLatencyMs: number;
  stdDevNetworkLatencyMs: number;
  /** Varianca e vonesës së rrjetit, në ms² (katrori i devijimit standard). */
  varianceNetworkLatencyMs2: number;
  jitterMs: number;
  avgResponseBytes: number;
  throughputKbps: number;
}

// ---------- Rrjeti radio 5G ----------
export type RadioDevice = 'obu' | 'phone';

export interface GnbSite {
  id: string;
  name: string;
  lat: number;
  lng: number;
  heightM: number;
  txPowerDbm: number;
  antennaGainDbi: number;
  frequencyGhz: number;
  bandwidthMhz: number;
}

export interface RadioCellsInfo {
  source: string;
  band: string;
  sites: GnbSite[];
  model: { pathLoss: string; noisePerReDbm: number; handoverHysteresisDb: number; coverageThresholdDbm: number; goodThresholdDbm: number; note: string };
}

export interface RadioCoverage {
  stepM: number;
  bounds: { south: number; west: number; north: number; east: number };
  /** [lat, lng, rsrp, sinr, indeksi i qelizës] */
  cells: [number, number, number, number, number][];
}

export interface RadioProfilePoint { distanceM: number; lat: number; lng: number; cellId: string; rsrpDbm: number; sinrDb: number; perUserMbps: number }
export interface RadioHandover { distanceM: number; from: string; to: string }
export interface RadioSummary {
  coveragePct: number; goodPct: number; avgRsrpDbm: number; minRsrpDbm: number; avgSinrDb: number;
  avgPerUserMbps: number; minPerUserMbps: number; handovers: number; handoversPerKm: number; lengthKm: number;
}
export interface RadioProfileResponse { lineId: string; lineNumber: string; summary: RadioSummary; handovers: RadioHandover[]; points: RadioProfilePoint[] }

export interface RadioNetworkSummary {
  overall: {
    totalLengthKm: number; coveragePct: number; goodPct: number; avgRsrpDbm: number; avgSinrDb: number;
    avgPerUserMbps: number; handovers: number; handoversPerKm: number;
  };
  lines: { lineId: string; number: string; color: string; summary: RadioSummary }[];
}

export interface RadioBusRow { busId: string; line: string; cell: string; rsrpDbm: number; sinrDb: number; perUserMbps: number }
export interface RadioBusesResponse { handoversSinceStart: number; buses: RadioBusRow[] }

export interface RadioSliceInfo { id: string; name: string; sst: number; goal: string; ituTarget: string; use: string }
export interface RadioServiceInfo { id: string; name: string; sliceId: string; sst: number; fiveQi: number; qosType: string; pdbMs: number; rateKbps: number; direction: string }
export interface RadioSlicesResponse { slices: RadioSliceInfo[]; services: RadioServiceInfo[]; note: string }

export interface RadioArch { id: string; name: string; description: string; radioMs: number; transportMs: number; internetMs: number; processingMs: number; totalRttMs: number }
export interface RadioLatencyResponse {
  cloudRttMs: number;
  architectures: RadioArch[];
  services: { id: string; name: string; pdbMs: number; requiredRttMs: number; meets: Record<string, boolean> }[];
  note: string;
}

export interface LinkBudgetResult {
  distanceM: number; pathLossDb: number; rsrpDbm: number; noiseDbm: number; snrDb: number;
  spectralEfficiency: number; layers: number; peakMbps: number; perUserMbps: number; quality: string;
}

export interface PerfSample {
  seq: number;
  timestamp: string;
  clientLatencyMs: number;
  serverProcessingMs: number;
  renderMs: number;
  responseBytes: number;
  success: boolean;
  error?: string | null;
}

export interface PerfSessionSummary {
  id: string;
  tag: '4G' | '5G';
  emulatedMode: '4G' | '5G' | null;
  stationId: string;
  durationMinutes: number;
  intervalSeconds: number;
  startedAt: string;
  endedAt: string;
  detectedNetworkType: string | null;
  detectedEffectiveType: string | null;
  detectedDownlinkMbps: number | null;
  detectedRttMs: number | null;
  note: string | null;
  metrics: PerfMetrics;
}

export interface PerfCompare {
  byTag: Partial<Record<'4G' | '5G', { sessions: number; metrics: PerfMetrics }>>;
  improvement: null | {
    networkLatencyPct: number | null;
    p95LatencyPct: number | null;
    stdDevPct: number | null;
    jitterPct: number | null;
    throughputPct: number | null;
    clientLatencyPct: number | null;
  };
}

export interface PerfHistogramBin {
  fromMs: number;
  toMs: number;
  count4G: number;
  count5G: number;
  pct4G: number;
  pct5G: number;
}

export interface PerfHistogram {
  binWidthMs: number;
  samples4G: number;
  samples5G: number;
  bins: PerfHistogramBin[];
}
