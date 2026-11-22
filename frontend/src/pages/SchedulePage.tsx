import { useEffect, useMemo, useRef, useState } from 'react';
import { apiGet } from '../api/client';
import type { LineSchedule } from '../api/types';
import { Empty, LineChip, Segmented, Spinner } from '../components/ui';
import { useApp } from '../context/AppContext';

export function SchedulePage() {
  const { network, favorites, toggleFavoriteLine, stationsById } = useApp();
  const [lineId, setLineId] = useState<string>('L4');
  const [dir, setDir] = useState<'0' | '1'>('0');
  const [data, setData] = useState<LineSchedule[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const nextRef = useRef<HTMLSpanElement | null>(null);

  useEffect(() => {
    setData(null);
    apiGet<LineSchedule[]>(`/api/lines/${lineId}/schedule`)
      .then(setData)
      .catch((e: Error) => setError(e.message));
  }, [lineId]);

  const sched = data?.[Number(dir)];
  const line = network?.lines.find((l) => l.id === lineId);

  const byHour = useMemo(() => {
    const m = new Map<string, string[]>();
    for (const d of sched?.departures ?? []) {
      const h = d.slice(0, 2);
      m.set(h, [...(m.get(h) ?? []), d.slice(3)]);
    }
    return [...m.entries()];
  }, [sched]);

  useEffect(() => {
    nextRef.current?.scrollIntoView({ block: 'center', behavior: 'smooth' });
  }, [sched]);

  if (!network) return <div className="center-fill"><Spinner /></div>;
  const nextDep = sched?.next[0];
  const stops = line ? (dir === '0' ? line.stationIds : [...line.stationIds].reverse()) : [];

  return (
    <div className="page">
      <div className="hscroll mb" role="tablist" aria-label="Linjat">
        {network.lines.map((l) => (
          <button key={l.id} className={`line-tab ${l.id === lineId ? 'active' : ''}`} onClick={() => setLineId(l.id)} style={{ ['--line' as string]: l.color }}>
            <LineChip number={l.number} color={l.color} />
            <span className="small">çdo {l.frequencyMinutes}′</span>
          </button>
        ))}
      </div>

      {line && (
        <div className="card mb">
          <div className="row-between">
            <div>
              <div className="big">Linja {line.number}</div>
              <div className="muted">
                {line.from} ⇄ {line.to}
              </div>
            </div>
            <button className={`star ${favorites.lines.includes(line.id) ? 'on' : ''}`} onClick={() => toggleFavoriteLine(line.id)} aria-label="Linjë e preferuar (njoftime për vonesa)">
              {favorites.lines.includes(line.id) ? '★' : '☆'}
            </button>
          </div>
          <div className="facts-inline">
            <span>⏱ Frekuenca: <b>{line.frequencyMinutes} min</b></span>
            <span>🛣 {line.lengthKm} km</span>
            <span>🕒 ~{Math.round(line.plannedTripMinutes)} min udhëtim</span>
          </div>
          <p className="muted small">★ = linjë e preferuar: merrni njoftime kur ka vonesa.</p>
        </div>
      )}

      {line && (
        <Segmented<'0' | '1'>
          value={dir}
          onChange={setDir}
          options={[
            { value: '0', label: `→ ${line.to}` },
            { value: '1', label: `→ ${line.from}` },
          ]}
        />
      )}

      {error && <Empty>Gabim: {error}</Empty>}
      {!sched && !error && <Spinner />}
      {sched && (
        <>
          <div className="next-deps">
            <span className="muted">Nisjet e ardhshme nga {sched.from}:</span>
            {sched.next.length ? sched.next.map((n) => <b key={n} className="pill">{n}</b>) : <span>Shërbimi ka përfunduar për sot (06:00 – 00:00).</span>}
          </div>

          <details className="card mb">
            <summary>Stacionet ({stops.length})</summary>
            <ol className="stops">
              {stops.map((s) => (
                <li key={s}>{stationsById[s]?.name ?? s}</li>
              ))}
            </ol>
          </details>

          <div className="timetable" aria-label="Orari i plotë">
            {byHour.map(([h, mins]) => (
              <div className="tt-row" key={h}>
                <div className="tt-hour">{h}</div>
                <div className="tt-mins">
                  {mins.map((m) => {
                    const t = `${h}:${m}`;
                    const isNext = t === nextDep;
                    return (
                      <span key={m} ref={isNext ? nextRef : undefined} className={`tt-min ${isNext ? 'next' : ''}`}>
                        {m}
                      </span>
                    );
                  })}
                </div>
              </div>
            ))}
          </div>
        </>
      )}
    </div>
  );
}
