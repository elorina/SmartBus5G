import { useEffect, useRef, useState } from 'react';
import { API_BASE, apiGet } from '../api/client';
import type { Bus, BusAlert, NetMode } from '../api/types';

export type Transport = 'connecting' | 'sse' | 'polling' | 'offline';

interface BusesPayload {
  buses: Bus[];
  serverTime: string;
  latestAlertId?: number;
}

/**
 * Përditësime live të flotës:
 *  1. Server-Sent Events (çdo 2.5 s në 5G, 5 s në 4G)
 *  2. Nëse SSE dështon/nuk mbështetet → "Polling" si rezervë, me riprovë të SSE çdo 30 s.
 */
export function useLiveBuses(mode: NetMode, onAlert: (a: BusAlert) => void) {
  const [buses, setBuses] = useState<Bus[]>([]);
  const [lastUpdated, setLastUpdated] = useState<number | null>(null);
  const [transport, setTransport] = useState<Transport>('connecting');
  const alertRef = useRef(onAlert);
  alertRef.current = onAlert;

  useEffect(() => {
    let closed = false;
    let es: EventSource | null = null;
    let pollTimer: number | undefined;
    let retryTimer: number | undefined;
    let errors = 0;
    let lastAlertId = 0;
    const intervalMs = mode === '4G' ? 5000 : 2500;

    const apply = (p: BusesPayload) => {
      setBuses(p.buses);
      setLastUpdated(Date.now());
    };

    const startPolling = () => {
      if (closed || pollTimer !== undefined) return;
      setTransport('polling');
      const tick = async () => {
        try {
          const p = await apiGet<BusesPayload>('/api/buses');
          if (closed) return;
          apply(p);
          if (lastAlertId === 0 && p.latestAlertId) lastAlertId = p.latestAlertId;
          else {
            const alerts = await apiGet<BusAlert[]>(`/api/alerts?after=${lastAlertId}`);
            for (const a of alerts) {
              lastAlertId = Math.max(lastAlertId, a.id);
              alertRef.current(a);
            }
          }
          setTransport(navigator.onLine ? 'polling' : 'offline');
        } catch {
          if (!closed) setTransport(navigator.onLine ? 'polling' : 'offline');
        }
      };
      void tick();
      pollTimer = window.setInterval(tick, intervalMs);
      // Riprovo SSE më vonë.
      retryTimer = window.setTimeout(() => {
        stopPolling();
        startSse();
      }, 30_000);
    };

    const stopPolling = () => {
      if (pollTimer !== undefined) window.clearInterval(pollTimer);
      if (retryTimer !== undefined) window.clearTimeout(retryTimer);
      pollTimer = undefined;
      retryTimer = undefined;
    };

    const startSse = () => {
      if (closed) return;
      if (typeof EventSource === 'undefined') {
        startPolling();
        return;
      }
      setTransport('connecting');
      errors = 0;
      const net = mode === 'real' ? '5G' : mode;
      es = new EventSource(`${API_BASE}/api/stream/buses?net=${net}`);
      es.addEventListener('buses', (ev) => {
        errors = 0;
        setTransport('sse');
        apply(JSON.parse((ev as MessageEvent).data));
      });
      es.addEventListener('alert', (ev) => {
        const a = JSON.parse((ev as MessageEvent).data) as BusAlert;
        lastAlertId = Math.max(lastAlertId, a.id);
        alertRef.current(a);
      });
      es.onerror = () => {
        errors++;
        if (errors >= 3 || es?.readyState === EventSource.CLOSED) {
          es?.close();
          es = null;
          startPolling();
        }
      };
    };

    startSse();
    return () => {
      closed = true;
      es?.close();
      stopPolling();
    };
  }, [mode]);

  return { buses, lastUpdated, transport };
}
