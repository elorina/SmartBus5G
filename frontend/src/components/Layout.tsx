import { useEffect, useState } from 'react';
import { NavLink, Outlet } from 'react-router-dom';
import type { NetMode } from '../api/types';
import { useApp } from '../context/AppContext';
import { formatAgo } from '../utils/format';
import { Segmented, Sheet } from './ui';

const icons = {
  map: 'M9 4 3 6v14l6-2 6 2 6-2V4l-6 2-6-2Zm0 0v14m6-12v14',
  stop: 'M12 21s-7-6.2-7-11a7 7 0 1 1 14 0c0 4.8-7 11-7 11Zm0-8.5a2.5 2.5 0 1 0 0-5 2.5 2.5 0 0 0 0 5Z',
  clock: 'M12 7v5l3 2m6-2a9 9 0 1 1-18 0 9 9 0 0 1 18 0Z',
  chart: 'M4 20V10m6 10V4m6 16v-7m4 7H2',
  gauge: 'M12 14l4-4M3.5 17a9 9 0 1 1 17 0',
  antenna: 'M12 12v9m-4 0h8M8.5 8.5a5 5 0 0 0 0 7m7-7a5 5 0 0 1 0 7M5.6 5.6a9 9 0 0 0 0 12.8m12.8-12.8a9 9 0 0 1 0 12.8M12 12.5a1.5 1.5 0 1 0 0-3 1.5 1.5 0 0 0 0 3Z',
};

function Icon({ d }: { d: string }) {
  return (
    <svg viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
      <path d={d} />
    </svg>
  );
}

const tabs = [
  { to: '/', label: 'Harta', icon: icons.map, end: true },
  { to: '/stations', label: 'Stacionet', icon: icons.stop },
  { to: '/schedule', label: 'Orari', icon: icons.clock },
  { to: '/operator', label: 'Operatori', icon: icons.chart },
  { to: '/radio', label: 'Rrjeti 5G', icon: icons.antenna },
  { to: '/perf', label: 'Testi', icon: icons.gauge },
];

function useNow(ms = 1000) {
  const [now, setNow] = useState(Date.now());
  useEffect(() => {
    const t = window.setInterval(() => setNow(Date.now()), ms);
    return () => window.clearInterval(t);
  }, [ms]);
  return now;
}

export function Layout() {
  const { transport, lastUpdated, mode, setMode, netInfo, notificationsEnabled, enableNotifications, networkError, network } = useApp();
  const [settingsOpen, setSettingsOpen] = useState(false);
  const now = useNow();

  const transportLabel = {
    connecting: 'Duke u lidhur…',
    sse: 'Drejtpërdrejt (SSE)',
    polling: 'Rezervë (kërkesa periodike)',
    offline: 'Pa lidhje',
  }[transport];

  const netLabel = mode === 'real' ? netInfo.label : `${mode} (emulim)`;

  return (
    <div className="app">
      <header className="topbar">
        <div className="brand">
          <img src="/icon.svg" alt="" width={28} height={28} />
          <div>
            <div className="brand-name">SmartBus 5G</div>
            <div className="brand-sub">Prishtina</div>
          </div>
        </div>
        <button className="net-pill" onClick={() => setSettingsOpen(true)} aria-label="Cilësimet e rrjetit">
          <span className={`live-dot live-${transport}`} aria-hidden />
          <span className="net-pill-text">
            <span>{netLabel}</span>
            <span className="muted">{lastUpdated ? formatAgo(now - lastUpdated) : transportLabel}</span>
          </span>
        </button>
      </header>

      {networkError && !network && (
        <div className="banner banner-bad">Serveri nuk përgjigjet ({networkError}). Duke riprovuar…</div>
      )}

      <main className="content">
        <Outlet />
      </main>

      <nav className="bottomnav" aria-label="Navigimi kryesor">
        {tabs.map((t) => (
          <NavLink key={t.to} to={t.to} end={t.end} className={({ isActive }) => (isActive ? 'active' : '')}>
            <Icon d={t.icon} />
            <span>{t.label}</span>
          </NavLink>
        ))}
      </nav>

      <Toasts />

      <Sheet open={settingsOpen} onClose={() => setSettingsOpen(false)} title="Rrjeti dhe lidhja">
        <div className="stack">
          <section>
            <h4>Emulimi i rrjetit</h4>
            <Segmented<NetMode>
              value={mode}
              onChange={setMode}
              options={[
                { value: 'real', label: 'Rrjet real' },
                { value: '5G', label: '5G' },
                { value: '4G', label: '4G' },
              ]}
            />
            <p className="muted small">
              <b>Rrjet real</b>: nuk shtohet vonesë; përdoret rrjeti i telefonit ashtu siç është. <b>5G ose 4G</b>: serveri
              shton vonesë të simuluar (5G rreth 12 ms, 4G rreth 55 ms, me pak luhatje). Me 5G autobusët përditësohen çdo
              2.5 sekonda, me 4G çdo 5 sekonda.
            </p>
          </section>
          <section>
            <h4>Lidhja me serverin</h4>
            <dl className="facts">
              <div>
                <dt>Mënyra e përditësimit</dt>
                <dd>{transportLabel}</dd>
              </div>
              <div>
                <dt>Përditësimi i fundit</dt>
                <dd>{lastUpdated ? formatAgo(now - lastUpdated) : '–'}</dd>
              </div>
            </dl>
          </section>
          <section>
            <h4>Rrjeti që zbulon shfletuesi</h4>
            {netInfo.supported ? (
              <dl className="facts">
                <div>
                  <dt>Lloji</dt>
                  <dd>{netInfo.type ?? 'i panjohur'}</dd>
                </div>
                <div>
                  <dt>Shpejtësia e vlerësuar</dt>
                  <dd>{netInfo.effectiveType ?? '–'}</dd>
                </div>
                <div>
                  <dt>Shpejtësia e shkarkimit</dt>
                  <dd>{netInfo.downlinkMbps != null ? `${netInfo.downlinkMbps} Mbps` : '–'}</dd>
                </div>
                <div>
                  <dt>Koha e vajtjes-ardhjes (RTT)</dt>
                  <dd>{netInfo.rttMs != null ? `${netInfo.rttMs} ms` : '–'}</dd>
                </div>
              </dl>
            ) : (
              <p className="muted small">Ky shfletues (p.sh. Safari në iPhone) nuk jep informacion për llojin e rrjetit, prandaj shfaqet “i panjohur”.</p>
            )}
            <p className="muted small">Shënim: shfletuesi mund të raportojë më së shumti “4G”. Për 5G zgjidh etiketën vetë te faqja “Testi 5G”.</p>
          </section>
          <section>
            <h4>Njoftimet</h4>
            {notificationsEnabled ? (
              <p className="small">✅ Të aktivizuara. Merrni njoftime për vonesat e linjave të preferuara dhe kur autobusi juaj afrohet.</p>
            ) : (
              <button className="btn" onClick={enableNotifications}>
                Aktivizo njoftimet
              </button>
            )}
          </section>
        </div>
      </Sheet>
    </div>
  );
}

function Toasts() {
  const { toasts, dismissToast } = useApp();
  return (
    <div className="toasts" aria-live="polite">
      {toasts.map((t) => (
        <button key={t.id} className={`toast toast-${t.tone}`} onClick={() => dismissToast(t.id)}>
          {t.text}
        </button>
      ))}
    </div>
  );
}
