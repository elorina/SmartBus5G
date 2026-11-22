import type { BusStatus } from '../api/types';

export const STATUS_LABEL: Record<BusStatus, string> = {
  'on-time': 'Në kohë',
  delayed: 'Me vonesë',
  'traffic-jam': 'Bllokadë trafiku',
};

export const STATUS_COLOR: Record<BusStatus, string> = {
  'on-time': 'var(--ok)',
  delayed: 'var(--warn)',
  'traffic-jam': 'var(--bad)',
};

/** "1 min", "< 1 min", "12 min" */
export function formatEta(seconds: number | null | undefined): string {
  if (seconds == null) return '–';
  if (seconds < 45) return 'Tani';
  const m = Math.round(seconds / 60);
  if (m < 60) return `${m} min`;
  return `${Math.floor(m / 60)} h ${m % 60} min`;
}

export function formatDelay(seconds: number): string {
  if (seconds < 60) return 'Në kohë';
  return `+${Math.round(seconds / 60)} min`;
}

export function formatClock(iso: string): string {
  return new Date(iso).toLocaleTimeString('sq-AL', { hour: '2-digit', minute: '2-digit', hour12: false });
}

export function formatAgo(ms: number): string {
  const s = Math.max(0, Math.round(ms / 1000));
  if (s < 60) return `para ${s} s`;
  return `para ${Math.round(s / 60)} min`;
}

export function formatDistance(m: number): string {
  return m < 1000 ? `${Math.round(m)} m` : `${(m / 1000).toFixed(1)} km`;
}

export function fmt(n: number | null | undefined, digits = 0): string {
  if (n == null || Number.isNaN(n)) return '–';
  return n.toLocaleString('sq-AL', { maximumFractionDigits: digits, minimumFractionDigits: digits });
}

export function haversine(lat1: number, lng1: number, lat2: number, lng2: number): number {
  const R = 6371000;
  const toRad = (d: number) => (d * Math.PI) / 180;
  const dLat = toRad(lat2 - lat1);
  const dLng = toRad(lng2 - lng1);
  const a = Math.sin(dLat / 2) ** 2 + Math.cos(toRad(lat1)) * Math.cos(toRad(lat2)) * Math.sin(dLng / 2) ** 2;
  return 2 * R * Math.asin(Math.min(1, Math.sqrt(a)));
}
