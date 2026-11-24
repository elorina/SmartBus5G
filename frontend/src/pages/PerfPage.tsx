import { useCallback, useEffect, useRef, useState } from 'react';
import { flushSync } from 'react-dom';
import { Bar, BarChart, CartesianGrid, Legend, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { apiGet, apiSend, downloadFile, timedGet } from '../api/client';
import type { Arrival, PerfCompare, PerfHistogram, PerfMetrics, PerfSample, PerfSessionSummary } from '../api/types';
import { Kpi, LineChip, Segmented } from '../components/ui';
import { useApp } from '../context/AppContext';
import { fmt, formatEta } from '../utils/format';
import { computeMetrics } from '../utils/stats';

type Tag = '4G' | '5G';

/** Çdo matje: emri shqip (me termin teknik në kllapa), njësia dhe shpjegimi i thjeshtë. */
const METRIC_ROWS: { key: keyof PerfMetrics; label: string; unit: string; better: 'low' | 'high'; hint: string }[] = [
  { key: 'avgNetworkLatencyMs', label: 'Vonesa e rrjetit (mesatare)', unit: 'ms', better: 'low',
    hint: 'Sa kohë humbet kërkesa në rrjet, pa kohën e përpunimit në server. Sa më e vogël, aq më mirë.' },
  { key: 'medianNetworkLatencyMs', label: 'Vonesa tipike (mediana)', unit: 'ms', better: 'low',
    hint: 'Vlera e mesit: gjysma e matjeve janë më të shpejta se kjo, gjysma më të ngadalta.' },
  { key: 'p95NetworkLatencyMs', label: 'Vonesa në rastet e ngadalta (P95)', unit: 'ms', better: 'low',
    hint: 'Në 95 nga 100 matje vonesa është më e vogël se kjo vlerë. Tregon sa e keqe bëhet vonesa në rastet më të ngadalta.' },
  { key: 'stdDevNetworkLatencyMs', label: 'Devijimi standard', unit: 'ms', better: 'low',
    hint: 'Sa largohen matjet nga mesatarja. Sa më i vogël, aq më i qëndrueshëm është rrjeti.' },
  { key: 'varianceNetworkLatencyMs2', label: 'Varianca', unit: 'ms²', better: 'low',
    hint: 'Katrori i devijimit standard. Rritet shumë shpejt kur ka matje shumë të ngadalta, ndaj është e ndjeshme ndaj luhatjeve të mëdha.' },
  { key: 'jitterMs', label: 'Luhatja e vonesës (jitter)', unit: 'ms', better: 'low',
    hint: 'Sa ndryshon vonesa nga një matje te tjetra. Sa më e vogël, aq më i parashikueshëm është rrjeti.' },
  { key: 'throughputKbps', label: 'Shpejtësia e transferimit (throughput)', unit: 'kbps', better: 'high',
    hint: 'Sa të dhëna kalojnë për sekondë, në kilobit për sekondë. Sa më e madhe, aq më mirë.' },
  { key: 'avgClientLatencyMs', label: 'Koha totale e kërkesës', unit: 'ms', better: 'low',
    hint: 'Nga dërgimi i kërkesës në telefon deri në marrjen e përgjigjes.' },
  { key: 'avgServerMs', label: 'Përpunimi në server', unit: 'ms', better: 'low',
    hint: 'Sa kohë i duhet serverit ta përgatisë përgjigjen.' },
  { key: 'avgRenderMs', label: 'Shfaqja në ekran (render)', unit: 'ms', better: 'low',
    hint: 'Sa kohë i duhet ndërfaqes ta vizatojë përgjigjen në ekran.' },
  { key: 'avgResponseBytes', label: 'Madhësia e përgjigjes', unit: 'B', better: 'low',
    hint: 'Sa bajte ka çdo përgjigje nga serveri.' },
  { key: 'errorRatePct', label: 'Shkalla e gabimeve', unit: '%', better: 'low',
    hint: 'Përqindja e kërkesave që kanë dështuar.' },
];

/** Numri i shifrave pas presjes: vlerat e vogla shfaqen me 2 shifra, të mëdhatë pa presje. */
const decimals = (v: number, unit: string) => (unit === 'B' || unit === 'kbps' ? 0 : v < 10 ? 2 : 0);

export function PerfPage() {
  const { network, netInfo, pushToast, stationsById } = useApp();
  const [tag, setTag] = useState<Tag>('5G');
  const [emulate, setEmulate] = useState(true);
  const [durationMin, setDurationMin] = useState(1);
  const [intervalSec, setIntervalSec] = useState(2);
  const [stationId, setStationId] = useState('S08');
  const [note, setNote] = useState('');

  const [running, setRunning] = useState(false);
  const [samples, setSamples] = useState<PerfSample[]>([]);
  const [elapsed, setElapsed] = useState(0);
  const [preview, setPreview] = useState<Arrival[] | null>(null);
  const [sessions, setSessions] = useState<PerfSessionSummary[]>([]);
  const [compare, setCompare] = useState<PerfCompare | null>(null);
  const [histogram, setHistogram] = useState<PerfHistogram | null>(null);
  const runRef = useRef(false);

  const refresh = useCallback(() => {
    apiGet<PerfSessionSummary[]>('/api/perf/sessions').then(setSessions).catch(() => {});
    apiGet<PerfCompare>('/api/perf/compare').then(setCompare).catch(() => {});
    apiGet<PerfHistogram>('/api/perf/histogram').then(setHistogram).catch(() => {});
  }, []);
  useEffect(refresh, [refresh]);
  useEffect(() => () => void (runRef.current = false), []);

  const start = async () => {
    const durationMs = durationMin * 60_000;
    const intervalMs = intervalSec * 1000;
    const mode = emulate ? tag : 'real';
    const startedAt = new Date();
    const collected: PerfSample[] = [];
    runRef.current = true;
    setRunning(true);
    setSamples([]);
    setElapsed(0);

    const t0 = performance.now();
    let seq = 0;
    while (runRef.current && performance.now() - t0 < durationMs) {
      const loopStart = performance.now();
      seq++;
      let sample: PerfSample;
      try {
        const r = await timedGet(`/api/perf/probe?stationId=${stationId}`, mode);
        const r0 = performance.now();
        flushSync(() => setPreview(r.body.arrivals as Arrival[]));
        await new Promise<void>((res) => requestAnimationFrame(() => res()));
        const renderMs = performance.now() - r0;
        sample = {
          seq, timestamp: new Date().toISOString(), clientLatencyMs: r.clientMs, serverProcessingMs: r.serverMs,
          renderMs, responseBytes: r.bytes, success: true,
        };
      } catch (e) {
        sample = {
          seq, timestamp: new Date().toISOString(), clientLatencyMs: 0, serverProcessingMs: 0,
          renderMs: 0, responseBytes: 0, success: false, error: (e as Error).message,
        };
      }
      collected.push(sample);
      setSamples([...collected]);
      setElapsed(performance.now() - t0);
      const wait = intervalMs - (performance.now() - loopStart);
      if (wait > 0 && runRef.current) await new Promise((res) => setTimeout(res, wait));
    }
    runRef.current = false;
    setRunning(false);
    setElapsed(Math.min(durationMs, performance.now() - t0));

    if (collected.length === 0) return;
    try {
      await apiSend('POST', '/api/perf/sessions', {
        tag,
        emulatedMode: emulate ? tag : null,
        stationId,
        durationMinutes: durationMin,
        intervalSeconds: intervalSec,
        startedAt: startedAt.toISOString(),
        endedAt: new Date().toISOString(),
        detectedNetworkType: netInfo.type,
        detectedEffectiveType: netInfo.effectiveType,
        detectedDownlinkMbps: netInfo.downlinkMbps,
        detectedRttMs: netInfo.rttMs,
        note: note || null,
        samples: collected,
      });
      pushToast(`Testi ${tag} u ruajt (${collected.length} matje).`, 'ok');
      refresh();
    } catch (e) {
      pushToast(`Ruajtja dështoi: ${(e as Error).message}`, 'bad');
    }
  };

  const live = computeMetrics(samples);
  const chartData = samples.filter((s) => s.success).map((s) => ({ seq: s.seq, net: Math.round(Math.max(0, s.clientLatencyMs - s.serverProcessingMs)) }));
  const g4 = compare?.byTag['4G']?.metrics;
  const g5 = compare?.byTag['5G']?.metrics;
  const barData = [
    { name: 'Vonesa', '4G': g4?.avgNetworkLatencyMs ?? 0, '5G': g5?.avgNetworkLatencyMs ?? 0 },
    { name: 'P95', '4G': g4?.p95NetworkLatencyMs ?? 0, '5G': g5?.p95NetworkLatencyMs ?? 0 },
    { name: 'Dev. standard', '4G': g4?.stdDevNetworkLatencyMs ?? 0, '5G': g5?.stdDevNetworkLatencyMs ?? 0 },
    { name: 'Luhatja', '4G': g4?.jitterMs ?? 0, '5G': g5?.jitterMs ?? 0 },
  ];
  const histData = (histogram?.bins ?? []).map((b) => ({ range: `${b.fromMs}–${b.toMs}`, '4G': b.pct4G, '5G': b.pct5G }));
  const progress = Math.min(100, (100 * elapsed) / (durationMin * 60_000));

  return (
    <div className="page">
      <h2 className="mb-s">Testi i performancës 4G kundrejt 5G</h2>
      <p className="muted small mb-s">
        Testi dërgon kërkesa të shpeshta te serveri dhe mat sa shpejt dhe sa i qëndrueshëm është rrjeti. Bëj një test me etiketën 4G
        dhe një me 5G, pastaj shiko krahasimin më poshtë.
      </p>

      <div className="card mb">
        <div className="form-grid">
          <label>
            <span>Rrjeti që po teston (etiketa)</span>
            <Segmented<Tag> value={tag} onChange={setTag} options={[{ value: '5G', label: '5G' }, { value: '4G', label: '4G' }]} />
          </label>
          <label>
            <span>Si matet vonesa</span>
            <Segmented<'emu' | 'real'>
              value={emulate ? 'emu' : 'real'}
              onChange={(v) => setEmulate(v === 'emu')}
              options={[{ value: 'emu', label: 'Simulim nga serveri' }, { value: 'real', label: 'Rrjet real' }]}
            />
          </label>
          <label>
            <span>Sa zgjat testi (minuta)</span>
            <input className="input" type="number" min={0.25} max={30} step={0.25} value={durationMin} disabled={running} onChange={(e) => setDurationMin(Math.max(0.25, Math.min(30, Number(e.target.value) || 1)))} />
          </label>
          <label>
            <span>Çdo sa sekonda bëhet një matje</span>
            <input className="input" type="number" min={0.5} max={60} step={0.5} value={intervalSec} disabled={running} onChange={(e) => setIntervalSec(Math.max(0.5, Math.min(60, Number(e.target.value) || 2)))} />
          </label>
          <label className="span-2">
            <span>Stacioni për të cilin matet</span>
            <select className="input select" value={stationId} disabled={running} onChange={(e) => setStationId(e.target.value)}>
              {network?.stations.map((s) => (
                <option key={s.id} value={s.id}>{s.name}</option>
              ))}
            </select>
          </label>
          <label className="span-2">
            <span>Shënim (nuk është i detyrueshëm)</span>
            <input className="input" value={note} maxLength={200} disabled={running} placeholder="p.sh. Telefoni X, në qendër, ora 14:00" onChange={(e) => setNote(e.target.value)} />
          </label>
        </div>
        <p className="muted small">
          {emulate
            ? `Serveri shton vonesë të simuluar ${tag} (rreth ${tag === '5G' ? 12 : 55} ms), prandaj testi punon në çdo rrjet, edhe në Wi-Fi.`
            : `Pa simulim: testi matet në rrjetin që po përdor telefoni. Lidhu vërtet me ${tag} dhe etiketa ${tag} ruhet bashkë me rezultatet.`}{' '}
          Rrjeti që zbulon shfletuesi: <b>{netInfo.label}</b>
          {netInfo.rttMs != null && <> · koha e vajtjes-ardhjes (RTT) rreth {netInfo.rttMs} ms</>}. Do të merren rreth{' '}
          {Math.floor((durationMin * 60) / intervalSec)} matje.
        </p>
        <div className="row gap-s">
          {!running ? (
            <button className="btn btn-primary grow" onClick={start}>▶ Fillo testin</button>
          ) : (
            <button className="btn btn-bad grow" onClick={() => (runRef.current = false)}>■ Ndalo</button>
          )}
        </div>
        {(running || samples.length > 0) && (
          <div className="progress mt" aria-label="Progresi i testit">
            <div className="progress-fill" style={{ width: `${progress}%` }} />
          </div>
        )}
      </div>

      {samples.length > 0 && (
        <div className="card mb">
          <div className="row-between">
            <h3>Rezultatet gjatë testit – {tag}</h3>
            <span className="muted small">{live.samples} matje · {live.failed} dështime</span>
          </div>
          <div className="kpis kpis-4">
            <Kpi label="Vonesa e rrjetit" value={`${fmt(live.avgNetworkLatencyMs)} ms`} />
            <Kpi label="Rastet e ngadalta (P95)" value={`${fmt(live.p95NetworkLatencyMs)} ms`} />
            <Kpi label="Luhatja (jitter)" value={`${fmt(live.jitterMs)} ms`} />
            <Kpi label="Shpejtësia (throughput)" value={`${fmt(live.throughputKbps)} kbps`} />
            <Kpi label="Varianca" value={`${fmt(live.varianceNetworkLatencyMs2, live.varianceNetworkLatencyMs2 < 10 ? 2 : 0)} ms²`} />
            <Kpi label="Përpunimi në server" value={`${fmt(live.avgServerMs, 2)} ms`} />
            <Kpi label="Shfaqja në ekran" value={`${fmt(live.avgRenderMs, 1)} ms`} />
            <Kpi label="Gabime" value={`${fmt(live.errorRatePct, 1)}%`} />
          </div>
          <div className="chart">
            <ResponsiveContainer width="100%" height={170}>
              <LineChart data={chartData} margin={{ top: 8, right: 8, bottom: 0, left: -18 }}>
                <CartesianGrid stroke="var(--grid)" vertical={false} />
                <XAxis dataKey="seq" tick={{ fontSize: 11, fill: 'var(--muted)' }} />
                <YAxis tick={{ fontSize: 11, fill: 'var(--muted)' }} unit="" />
                <Tooltip formatter={(v) => [`${v} ms`, 'Vonesa e rrjetit']} labelFormatter={(l) => `Matja ${l}`} contentStyle={{ background: 'var(--card)', border: '1px solid var(--border)', borderRadius: 8 }} />
                <Line type="monotone" dataKey="net" stroke={tag === '5G' ? 'var(--c5g)' : 'var(--c4g)'} dot={false} strokeWidth={2} isAnimationActive={false} />
              </LineChart>
            </ResponsiveContainer>
          </div>
          {preview && (
            <details className="mt">
              <summary className="small">Përgjigja e fundit e shfaqur ({stationsById[stationId]?.name})</summary>
              <ul className="mini-arrivals">
                {preview.slice(0, 5).map((a) => (
                  <li key={a.busId}>
                    <LineChip number={a.lineNumber} color={a.lineColor} size="sm" /> → {a.destination} <b>{formatEta(a.etaSeconds)}</b>
                  </li>
                ))}
              </ul>
            </details>
          )}
        </div>
      )}

      <div className="card mb">
        <h3>Krahasimi 4G kundrejt 5G (të gjitha testet)</h3>
        {!g4 || !g5 ? (
          <p className="muted small">Për të parë krahasimin duhet të bësh të paktën një test me etiketën 4G dhe një me etiketën 5G.</p>
        ) : (
          <>
            <div className="chart">
              <ResponsiveContainer width="100%" height={200}>
                <BarChart data={barData} margin={{ top: 8, right: 8, bottom: 0, left: -18 }}>
                  <CartesianGrid stroke="var(--grid)" vertical={false} />
                  <XAxis dataKey="name" tick={{ fontSize: 11, fill: 'var(--muted)' }} />
                  <YAxis tick={{ fontSize: 11, fill: 'var(--muted)' }} />
                  <Tooltip formatter={(v) => `${v} ms`} contentStyle={{ background: 'var(--card)', border: '1px solid var(--border)', borderRadius: 8 }} />
                  <Legend wrapperStyle={{ fontSize: 12 }} />
                  <Bar dataKey="4G" fill="var(--c4g)" radius={[4, 4, 0, 0]} />
                  <Bar dataKey="5G" fill="var(--c5g)" radius={[4, 4, 0, 0]} />
                </BarChart>
              </ResponsiveContainer>
            </div>
            {histData.length > 0 && (
              <>
                <h4 className="mt">Shpërndarja e vonesës (histogramë)</h4>
                <p className="muted small">
                  Sa përqind e matjeve bien në çdo interval vonese ({histogram?.samples4G} matje 4G, {histogram?.samples5G} matje 5G).
                  Një shpërndarje më e ngushtë dhe më majtas do të thotë rrjet më i shpejtë dhe më i qëndrueshëm.
                </p>
                <div className="chart">
                  <ResponsiveContainer width="100%" height={220}>
                    <BarChart data={histData} margin={{ top: 8, right: 8, bottom: 0, left: -18 }}>
                      <CartesianGrid stroke="var(--grid)" vertical={false} />
                      <XAxis dataKey="range" tick={{ fontSize: 10, fill: 'var(--muted)' }} interval="preserveStartEnd" minTickGap={14} />
                      <YAxis tick={{ fontSize: 11, fill: 'var(--muted)' }} unit="%" />
                      <Tooltip formatter={(v) => `${v}%`} labelFormatter={(l) => `${l} ms`} contentStyle={{ background: 'var(--card)', border: '1px solid var(--border)', borderRadius: 8 }} />
                      <Legend wrapperStyle={{ fontSize: 12 }} />
                      <Bar dataKey="4G" fill="var(--c4g)" radius={[3, 3, 0, 0]} />
                      <Bar dataKey="5G" fill="var(--c5g)" radius={[3, 3, 0, 0]} />
                    </BarChart>
                  </ResponsiveContainer>
                </div>
              </>
            )}
            <div className="table-wrap">
              <table className="table table-wrap-first">
                <thead>
                  <tr><th>Matja</th><th>4G</th><th>5G</th><th>Ndryshimi</th></tr>
                </thead>
                <tbody>
                  {METRIC_ROWS.map((r) => {
                    const a = g4[r.key];
                    const b = g5[r.key];
                    const imp = a ? (r.better === 'low' ? (a - b) / a : (b - a) / a) * 100 : null;
                    return (
                      <tr key={r.key}>
                        <td>{r.label}</td>
                        <td>{fmt(a, decimals(a, r.unit))} {r.unit}</td>
                        <td>{fmt(b, decimals(b, r.unit))} {r.unit}</td>
                        <td className={imp == null ? '' : imp >= 0 ? 'good' : 'badc'}>{imp == null ? '–' : `${imp >= 0 ? '▲' : '▼'} ${fmt(Math.abs(imp))}%`}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
            <p className="muted small">
              Teste të krahasuara: {compare?.byTag['4G']?.sessions} me 4G dhe {compare?.byTag['5G']?.sessions} me 5G.
              Kolona “Ndryshimi” tregon sa është 5G më mirë (▲) ose më keq (▼) se 4G. Grafiku nuk e përfshin variancën,
              sepse njësia e saj (ms²) është shumë më e madhe dhe do t’i fshihte të tjerat.
            </p>
            <details className="mt">
              <summary className="small">Çfarë do të thotë secila matje?</summary>
              <dl className="glossary">
                {METRIC_ROWS.map((r) => (
                  <div key={r.key}>
                    <dt><b>{r.label}</b> ({r.unit})</dt>
                    <dd className="muted small">{r.hint}</dd>
                  </div>
                ))}
              </dl>
              <p className="muted small">Vonesa e rrjetit = koha totale e kërkesës − koha e përpunimit në server.</p>
            </details>
          </>
        )}
      </div>

      <div className="card">
        <h3>Testet e ruajtura</h3>
        {sessions.length === 0 ? (
          <p className="muted small">Ende nuk është ruajtur asnjë test.</p>
        ) : (
          <ul className="sessions">
            {sessions.map((s) => (
              <li key={s.id} className="session">
                <div className="row-between">
                  <span className="row gap-xs">
                    <span className={`tag tag-${s.tag}`}>{s.tag}</span>
                    <span className="small">{new Date(s.startedAt).toLocaleString('sq-AL', { dateStyle: 'short', timeStyle: 'short' })}</span>
                    {s.emulatedMode && <span className="muted small">· simuluar</span>}
                  </span>
                  <span className="muted small">{s.metrics.samples} matje</span>
                </div>
                <div className="small">
                  Vonesa <b>{fmt(s.metrics.avgNetworkLatencyMs)} ms</b> · P95 {fmt(s.metrics.p95NetworkLatencyMs)} ms · luhatja{' '}
                  {fmt(s.metrics.jitterMs)} ms · varianca {fmt(s.metrics.varianceNetworkLatencyMs2, s.metrics.varianceNetworkLatencyMs2 < 10 ? 2 : 0)} ms² ·{' '}
                  {fmt(s.metrics.throughputKbps)} kbps · {stationsById[s.stationId]?.name ?? s.stationId}
                </div>
                {s.note && <div className="muted small">“{s.note}”</div>}
                <div className="row gap-s mt-s">
                  <button className="btn btn-sm btn-ghost" onClick={() => downloadFile(`/api/perf/sessions/${s.id}/export?format=csv`, `session-${s.id}.csv`)}>CSV</button>
                  <button className="btn btn-sm btn-ghost" onClick={() => downloadFile(`/api/perf/sessions/${s.id}/export?format=json`, `session-${s.id}.json`)}>JSON</button>
                  <button
                    className="btn btn-sm btn-ghost danger"
                    onClick={async () => {
                      await apiSend('DELETE', `/api/perf/sessions/${s.id}`).catch(() => {});
                      refresh();
                    }}
                  >
                    Fshije
                  </button>
                </div>
              </li>
            ))}
          </ul>
        )}
      </div>
    </div>
  );
}
