import { useEffect, type ReactNode } from 'react';
import type { BusStatus } from '../api/types';
import { STATUS_LABEL } from '../utils/format';

export function StatusBadge({ status, compact }: { status: BusStatus; compact?: boolean }) {
  return (
    <span className={`status status-${status}`}>
      <span className="dot" aria-hidden />
      {!compact && STATUS_LABEL[status]}
    </span>
  );
}

export function LineChip({ number, color, size = 'md' }: { number: string; color: string; size?: 'sm' | 'md' | 'lg' }) {
  return (
    <span className={`line-chip line-chip-${size}`} style={{ background: color }}>
      {number}
    </span>
  );
}

export function OccupancyBar({ pct }: { pct: number }) {
  const level = pct < 50 ? 'low' : pct < 85 ? 'mid' : 'high';
  const label = pct < 50 ? 'Ka vende' : pct < 85 ? 'Mesatarisht plot' : 'Shumë plot';
  return (
    <span className="occ" title={`${Math.round(pct)}% e kapacitetit`}>
      <span className="occ-bar">
        <span className={`occ-fill occ-${level}`} style={{ width: `${Math.min(100, pct)}%` }} />
      </span>
      <span className="occ-label">{label}</span>
    </span>
  );
}

/** Fletë poshtë (bottom sheet) – modeli standard mobil për detaje. */
export function Sheet({ open, onClose, title, children }: { open: boolean; onClose: () => void; title?: ReactNode; children: ReactNode }) {
  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && onClose();
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open, onClose]);
  if (!open) return null;
  return (
    <div className="sheet-backdrop" onClick={onClose}>
      <div className="sheet" role="dialog" aria-modal="true" onClick={(e) => e.stopPropagation()}>
        <div className="sheet-handle" aria-hidden />
        <div className="sheet-head">
          <div className="sheet-title">{title}</div>
          <button className="icon-btn" onClick={onClose} aria-label="Mbyll">
            ✕
          </button>
        </div>
        <div className="sheet-body">{children}</div>
      </div>
    </div>
  );
}

export function Empty({ children }: { children: ReactNode }) {
  return <div className="empty">{children}</div>;
}

export function Spinner() {
  return <div className="spinner" aria-label="Duke u ngarkuar" />;
}

export function Kpi({ label, value, hint, tone }: { label: string; value: ReactNode; hint?: ReactNode; tone?: 'ok' | 'warn' | 'bad' }) {
  return (
    <div className={`kpi ${tone ? `kpi-${tone}` : ''}`}>
      <div className="kpi-label">{label}</div>
      <div className="kpi-value">{value}</div>
      {hint && <div className="kpi-hint">{hint}</div>}
    </div>
  );
}

export function Segmented<T extends string>({ value, options, onChange, compact }: { value: T; options: { value: T; label: string }[]; onChange: (v: T) => void; compact?: boolean }) {
  return (
    <div className={`segmented${compact ? ' compact' : ''}`} role="tablist">
      {options.map((o) => (
        <button key={o.value} role="tab" aria-selected={o.value === value} className={o.value === value ? 'active' : ''} onClick={() => onChange(o.value)}>
          {o.label}
        </button>
      ))}
    </div>
  );
}
