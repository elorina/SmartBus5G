import type { NetMode } from './types';

/** Baza e API-së. Në zhvillim, Vite e përcjell /api te backend-i; në prodhim shërbehet nga i njëjti server. */
export const API_BASE = (import.meta.env.VITE_API_BASE as string | undefined) ?? '';

let currentMode: NetMode = 'real';

/** Mënyra e emulimit të rrjetit që i dërgohet serverit me çdo kërkesë (X-Network-Mode). */
export function setNetMode(mode: NetMode) {
  currentMode = mode;
}

export function getNetMode(): NetMode {
  return currentMode;
}

export class ApiError extends Error {
  constructor(public status: number, message: string) {
    super(message);
  }
}

const TOKEN_KEY = 'smartbus.operatorToken';

/** Token-i JWT i operatorit (ruhet vetëm për sesionin e shfletuesit). */
export function getAuthToken(): string | null {
  try {
    return sessionStorage.getItem(TOKEN_KEY);
  } catch {
    return null;
  }
}

function setAuthToken(token: string | null) {
  try {
    if (token) sessionStorage.setItem(TOKEN_KEY, token);
    else sessionStorage.removeItem(TOKEN_KEY);
  } catch {
    /* sessionStorage i padisponueshëm */
  }
}

export function logout() {
  setAuthToken(null);
}

/** Hyrja e operatorit. Hedh ApiError me mesazhin e serverit nëse dështon. */
export async function login(username: string, password: string): Promise<void> {
  const r = await apiSend<{ token: string }>('POST', '/api/auth/login', { username, password });
  setAuthToken(r.token);
}

function headers(extra?: HeadersInit, mode: NetMode = currentMode): Headers {
  const h = new Headers(extra);
  if (mode !== 'real') h.set('X-Network-Mode', mode);
  const token = getAuthToken();
  if (token) h.set('Authorization', `Bearer ${token}`);
  return h;
}

export async function apiGet<T>(path: string, signal?: AbortSignal): Promise<T> {
  const res = await fetch(`${API_BASE}${path}`, { headers: headers(), signal, cache: 'no-store' });
  if (!res.ok) throw new ApiError(res.status, `${res.status} ${res.statusText}`);
  return res.json() as Promise<T>;
}

export async function apiSend<T>(method: 'POST' | 'DELETE', path: string, body?: unknown): Promise<T> {
  const res = await fetch(`${API_BASE}${path}`, {
    method,
    headers: headers(body === undefined ? undefined : { 'Content-Type': 'application/json' }),
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (!res.ok) {
    let msg = `${res.status} ${res.statusText}`;
    try {
      const j = await res.json();
      if (j?.error) msg = j.error;
    } catch {
      /* pa trup JSON */
    }
    throw new ApiError(res.status, msg);
  }
  if (res.status === 204) return undefined as T;
  const text = await res.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

/** Kërkesë e matur për testin e performancës: kthen kohët, madhësinë dhe Server-Timing. */
export async function timedGet(path: string, mode: NetMode) {
  const t0 = performance.now();
  const res = await fetch(`${API_BASE}${path}`, { headers: headers(undefined, mode), cache: 'no-store' });
  const text = await res.text();
  const t1 = performance.now();
  if (!res.ok) throw new ApiError(res.status, `${res.status} ${res.statusText}`);
  const timing = res.headers.get('Server-Timing');
  const m = timing?.match(/dur=([\d.]+)/);
  const bytes = new TextEncoder().encode(text).length;
  const body = JSON.parse(text);
  const serverMs = m ? parseFloat(m[1]) : typeof body.serverMs === 'number' ? body.serverMs : 0;
  return { clientMs: t1 - t0, serverMs, bytes, body };
}

export async function downloadFile(path: string, fallbackName: string) {
  const res = await fetch(`${API_BASE}${path}`);
  if (!res.ok) throw new ApiError(res.status, res.statusText);
  const blob = await res.blob();
  const cd = res.headers.get('Content-Disposition');
  const name = cd?.match(/filename\*?=(?:UTF-8'')?"?([^";]+)"?/i)?.[1] ?? fallbackName;
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = decodeURIComponent(name);
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
