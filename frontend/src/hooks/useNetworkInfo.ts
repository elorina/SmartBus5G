import { useEffect, useState } from 'react';

/** Network Information API (navigator.connection) – mbështetet kryesisht në Chrome/Android; në iOS mungon. */
interface NetworkInformationLike extends EventTarget {
  type?: string;
  effectiveType?: string;
  downlink?: number;
  rtt?: number;
  saveData?: boolean;
}

export interface NetworkInfo {
  supported: boolean;
  online: boolean;
  type: string | null; // wifi | cellular | ethernet | unknown ...
  effectiveType: string | null; // slow-2g | 2g | 3g | 4g  (API nuk raporton kurrë "5g")
  downlinkMbps: number | null;
  rttMs: number | null;
  label: string;
}

function read(): NetworkInfo {
  const c = (navigator as Navigator & { connection?: NetworkInformationLike }).connection;
  const online = navigator.onLine;
  if (!c) {
    return { supported: false, online, type: null, effectiveType: null, downlinkMbps: null, rttMs: null, label: online ? 'I panjohur' : 'Pa lidhje' };
  }
  const type = c.type ?? null;
  const eff = c.effectiveType ?? null;
  let label = 'I panjohur';
  if (!online) label = 'Pa lidhje';
  else if (type === 'wifi') label = 'Wi-Fi';
  else if (type === 'ethernet') label = 'Ethernet';
  else if (type === 'cellular') label = eff === '4g' ? 'Celular (4G ose 5G)' : `Celular (${eff ?? '?'})`;
  else if (eff) label = `${eff.toUpperCase()} (vlerësim)`;
  return {
    supported: true,
    online,
    type,
    effectiveType: eff,
    downlinkMbps: c.downlink ?? null,
    rttMs: c.rtt ?? null,
    label,
  };
}

export function useNetworkInfo(): NetworkInfo {
  const [info, setInfo] = useState<NetworkInfo>(read);
  useEffect(() => {
    const update = () => setInfo(read());
    const c = (navigator as Navigator & { connection?: NetworkInformationLike }).connection;
    c?.addEventListener('change', update);
    window.addEventListener('online', update);
    window.addEventListener('offline', update);
    return () => {
      c?.removeEventListener('change', update);
      window.removeEventListener('online', update);
      window.removeEventListener('offline', update);
    };
  }, []);
  return info;
}
