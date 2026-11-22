import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { apiGet, setNetMode } from '../api/client';
import type { Arrival, Bus, BusAlert, BusLine, NetMode, NetworkData, Station } from '../api/types';
import { useLiveBuses, type Transport } from '../hooks/useLiveBuses';
import { useNetworkInfo, type NetworkInfo } from '../hooks/useNetworkInfo';
import { formatEta } from '../utils/format';

export interface Toast {
  id: number;
  text: string;
  tone: 'info' | 'ok' | 'warn' | 'bad';
}

export interface ArrivalWatch {
  stationId: string;
  busId: string;
  lineNumber: string;
  minutes: number;
}

interface Favorites {
  stations: string[];
  lines: string[];
}

interface AppState {
  network: NetworkData | null;
  networkError: string | null;
  stationsById: Record<string, Station>;
  linesById: Record<string, BusLine>;
  buses: Bus[];
  lastUpdated: number | null;
  transport: Transport;
  mode: NetMode;
  setMode: (m: NetMode) => void;
  netInfo: NetworkInfo;
  favorites: Favorites;
  toggleFavoriteStation: (id: string) => void;
  toggleFavoriteLine: (id: string) => void;
  alerts: BusAlert[];
  toasts: Toast[];
  pushToast: (text: string, tone?: Toast['tone']) => void;
  dismissToast: (id: number) => void;
  notificationsEnabled: boolean;
  enableNotifications: () => Promise<void>;
  watches: ArrivalWatch[];
  addWatch: (w: ArrivalWatch) => void;
  removeWatch: (stationId: string, busId: string) => void;
}

const Ctx = createContext<AppState | null>(null);

function load<T>(key: string, fallback: T): T {
  try {
    const raw = localStorage.getItem(key);
    return raw ? (JSON.parse(raw) as T) : fallback;
  } catch {
    return fallback;
  }
}

function save(key: string, value: unknown) {
  try {
    localStorage.setItem(key, JSON.stringify(value));
  } catch {
    /* storage i bllokuar */
  }
}

function notify(title: string, body: string) {
  if (typeof Notification === 'undefined' || Notification.permission !== 'granted') return;
  try {
    new Notification(title, { body, icon: '/icon.svg', tag: body });
  } catch {
    /* disa shfletues mobil kërkojnë Service Worker për njoftime */
  }
  navigator.vibrate?.(200);
}

export function AppProvider({ children }: { children: ReactNode }) {
  const [network, setNetwork] = useState<NetworkData | null>(null);
  const [networkError, setNetworkError] = useState<string | null>(null);
  const [mode, setModeState] = useState<NetMode>(() => load<NetMode>('sb.mode', 'real'));
  const [favorites, setFavorites] = useState<Favorites>(() => load('sb.favorites', { stations: [], lines: [] }));
  const [alerts, setAlerts] = useState<BusAlert[]>([]);
  const [toasts, setToasts] = useState<Toast[]>([]);
  const [watches, setWatches] = useState<ArrivalWatch[]>(() => load('sb.watches', []));
  const [notificationsEnabled, setNotificationsEnabled] = useState(
    () => typeof Notification !== 'undefined' && Notification.permission === 'granted',
  );
  const toastSeq = useRef(0);
  const netInfo = useNetworkInfo();

  setNetMode(mode);

  useEffect(() => {
    let cancelled = false;
    const loadNetwork = (attempt = 0) => {
      apiGet<NetworkData>('/api/network')
        .then((n) => !cancelled && (setNetwork(n), setNetworkError(null)))
        .catch((e: Error) => {
          if (cancelled) return;
          setNetworkError(e.message);
          window.setTimeout(() => loadNetwork(attempt + 1), Math.min(10_000, 1000 * 2 ** attempt));
        });
    };
    loadNetwork();
    return () => {
      cancelled = true;
    };
  }, []);

  const pushToast = useCallback((text: string, tone: Toast['tone'] = 'info') => {
    const id = ++toastSeq.current;
    setToasts((t) => [...t.slice(-2), { id, text, tone }]);
    window.setTimeout(() => setToasts((t) => t.filter((x) => x.id !== id)), 6000);
  }, []);

  const dismissToast = useCallback((id: number) => setToasts((t) => t.filter((x) => x.id !== id)), []);

  const favRef = useRef(favorites);
  favRef.current = favorites;

  const onAlert = useCallback(
    (a: BusAlert) => {
      setAlerts((list) => [a, ...list].slice(0, 50));
      // Njofto vetëm për linjat e preferuara (ose për të gjitha nëse s'ka preferenca).
      const favLines = favRef.current.lines;
      if (favLines.length > 0 && !favLines.includes(a.lineId)) return;
      const tone = a.to === 'on-time' ? 'ok' : a.to === 'delayed' ? 'warn' : 'bad';
      if (favLines.length > 0 || a.to === 'traffic-jam') {
        pushToast(a.message, tone);
        notify(`Linja ${a.lineNumber}`, a.message);
      }
    },
    [pushToast],
  );

  const { buses, lastUpdated, transport } = useLiveBuses(mode, onAlert);

  // Kontrollo "Më njofto kur autobusi është X min larg".
  useEffect(() => {
    if (watches.length === 0) return;
    let cancelled = false;
    const check = async () => {
      const byStation = [...new Set(watches.map((w) => w.stationId))];
      for (const sid of byStation) {
        try {
          const r = await apiGet<{ arrivals: Arrival[] }>(`/api/stations/${sid}/arrivals`);
          if (cancelled) return;
          for (const w of watches.filter((x) => x.stationId === sid)) {
            const arr = r.arrivals.find((a) => a.busId === w.busId);
            const name = network?.stations.find((s) => s.id === sid)?.name ?? sid;
            if (!arr) {
              setWatches((ws) => ws.filter((x) => !(x.stationId === sid && x.busId === w.busId)));
              continue;
            }
            if (arr.etaSeconds <= w.minutes * 60) {
              const text = `Linja ${w.lineNumber} mbërrin në ${name} për ${formatEta(arr.etaSeconds)}.`;
              pushToast(text, 'ok');
              notify('Autobusi po vjen', text);
              setWatches((ws) => ws.filter((x) => !(x.stationId === sid && x.busId === w.busId)));
            }
          }
        } catch {
          /* provo sërish në ciklin tjetër */
        }
      }
    };
    void check();
    const t = window.setInterval(check, 10_000);
    return () => {
      cancelled = true;
      window.clearInterval(t);
    };
  }, [watches, network, pushToast]);

  useEffect(() => save('sb.watches', watches), [watches]);
  useEffect(() => save('sb.favorites', favorites), [favorites]);

  const setMode = useCallback((m: NetMode) => {
    setNetMode(m);
    setModeState(m);
    save('sb.mode', m);
  }, []);

  const value = useMemo<AppState>(() => {
    const stationsById = Object.fromEntries((network?.stations ?? []).map((s) => [s.id, s]));
    const linesById = Object.fromEntries((network?.lines ?? []).map((l) => [l.id, l]));
    const toggle = (list: string[], id: string) => (list.includes(id) ? list.filter((x) => x !== id) : [...list, id]);
    return {
      network,
      networkError,
      stationsById,
      linesById,
      buses,
      lastUpdated,
      transport,
      mode,
      setMode,
      netInfo,
      favorites,
      toggleFavoriteStation: (id) => setFavorites((f) => ({ ...f, stations: toggle(f.stations, id) })),
      toggleFavoriteLine: (id) => setFavorites((f) => ({ ...f, lines: toggle(f.lines, id) })),
      alerts,
      toasts,
      pushToast,
      dismissToast,
      notificationsEnabled,
      enableNotifications: async () => {
        if (typeof Notification === 'undefined') {
          pushToast('Ky shfletues nuk i mbështet njoftimet. Njoftimet do shfaqen brenda aplikacionit.', 'warn');
          return;
        }
        const p = await Notification.requestPermission();
        setNotificationsEnabled(p === 'granted');
        pushToast(p === 'granted' ? 'Njoftimet u aktivizuan.' : 'Leja për njoftime u refuzua.', p === 'granted' ? 'ok' : 'warn');
      },
      watches,
      addWatch: (w) =>
        setWatches((ws) => [...ws.filter((x) => !(x.stationId === w.stationId && x.busId === w.busId)), w]),
      removeWatch: (stationId, busId) =>
        setWatches((ws) => ws.filter((x) => !(x.stationId === stationId && x.busId === busId))),
    };
  }, [network, networkError, buses, lastUpdated, transport, mode, setMode, netInfo, favorites, alerts, toasts, pushToast, dismissToast, notificationsEnabled, watches]);

  return <Ctx.Provider value={value}>{children}</Ctx.Provider>;
}

export function useApp(): AppState {
  const v = useContext(Ctx);
  if (!v) throw new Error('useApp duhet përdorur brenda <AppProvider>');
  return v;
}
