import { useEffect, useState } from 'react';
import { apiGet } from '../api/client';
import type { Arrival } from '../api/types';
import { useApp } from '../context/AppContext';

/** Mbërritjet për një stacion, rifreskohen sa herë vjen përditësim i flotës. */
export function useArrivals(stationId: string | null) {
  const { lastUpdated, mode } = useApp();
  const [arrivals, setArrivals] = useState<Arrival[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    setArrivals(null);
    setError(null);
  }, [stationId]);

  useEffect(() => {
    if (!stationId) return;
    const ctrl = new AbortController();
    apiGet<{ arrivals: Arrival[] }>(`/api/stations/${stationId}/arrivals`, ctrl.signal)
      .then((r) => {
        setArrivals(r.arrivals);
        setError(null);
      })
      .catch((e: Error) => e.name !== 'AbortError' && setError(e.message));
    return () => ctrl.abort();
    // rifresko me çdo "tick" të flotës (2.5 s / 5 s)
  }, [stationId, lastUpdated, mode]);

  return { arrivals, error };
}
