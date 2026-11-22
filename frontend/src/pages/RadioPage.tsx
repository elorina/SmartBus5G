import { useEffect, useState } from 'react';
import { CircleMarker, MapContainer, Polyline, Rectangle, TileLayer, Tooltip as MapTooltip } from 'react-leaflet';
import { Bar, BarChart, CartesianGrid, Legend, Line, LineChart, ReferenceLine, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { apiGet, apiSend } from '../api/client';
import type {
  LinkBudgetResult, RadioBusesResponse, RadioCellsInfo, RadioCoverage, RadioDevice, RadioLatencyResponse,
  RadioNetworkSummary, RadioProfileResponse, RadioSlicesResponse,
} from '../api/types';
import { Kpi, Segmented, Spinner } from '../components/ui';
import { useApp } from '../context/AppContext';
import { fmt } from '../utils/format';

type View = 'coverage' | 'line' | 'slices' | 'latency' | 'calc';
type Metric = 'rsrp' | 'sinr';

const PRISHTINA: [number, number] = [42.6595, 21.1650];
const tooltipStyle = { background: 'var(--card)', border: '1px solid var(--border)', borderRadius: 8 };
const axisTick = { fontSize: 11, fill: 'var(--muted)' };

const rsrpColor = (v: number) => (v >= -85 ? '#15803d' : v >= -95 ? '#65a30d' : v >= -100 ? '#eab308' : v >= -110 ? '#f97316' : '#dc2626');
const sinrColor = (v: number) => (v >= 20 ? '#15803d' : v >= 10 ? '#65a30d' : v >= 0 ? '#eab308' : v >= -5 ? '#f97316' : '#dc2626');

const RSRP_LEGEND = [
  { c: '#15803d', t: 'ndaj −85' }, { c: '#65a30d', t: '−85…−95' }, { c: '#eab308', t: '−95…−100' },
  { c: '#f97316', t: '−100…−110' }, { c: '#dc2626', t: 'nën −110 (dobët)' },
];
const SINR_LEGEND = [
  { c: '#15803d', t: 'mbi 20 dB' }, { c: '#65a30d', t: '10…20' }, { c: '#eab308', t: '0…10' },
  { c: '#f97316', t: '−5…0' }, { c: '#dc2626', t: 'nën −5' },
];

const DEVICE_OPTIONS: { value: RadioDevice; label: string }[] = [
  { value: 'obu', label: 'Pajisja e autobusit' },
  { value: 'phone', label: 'Telefoni brenda' },
];

/** Shpjegime të shkurtra për termat teknikë, në gjuhë të thjeshtë. */
function Glossary() {
  return (
    <details className="mt">
      <summary className="small">Çfarë do të thotë RSRP, SINR dhe handover?</summary>
      <dl className="glossary">
        <div><dt><b>RSRP</b> (dBm)</dt><dd className="muted small">Sa i fortë është sinjali që merr pajisja nga stacioni bazë. Sa më afër zeros, aq më i fortë: rreth −80 është shumë mirë, −110 është i dobët.</dd></div>
        <div><dt><b>SINR</b> (dB)</dt><dd className="muted small">Sa i pastër është sinjali krahasuar me ndërhyrjen nga stacionet e tjera dhe me zhurmën. Sa më i lartë, aq më e shpejtë është lidhja.</dd></div>
        <div><dt><b>Handover</b></dt><dd className="muted small">Ndërrimi automatik i stacionit bazë gjatë lëvizjes së autobusit, pa u ndërprerë lidhja.</dd></div>
        <div><dt><b>Pajisja e autobusit</b> dhe <b>telefoni brenda</b></dt><dd className="muted small">Pajisja e autobusit ka antenë në çati. Telefoni brenda humb rreth 9 dB nga trupi i mjetit, ndaj sinjali është më i dobët.</dd></div>
      </dl>
    </details>
  );
}

function useFetch<T>(path: string | null, deps: unknown[] = [], refreshMs = 0) {
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    if (!path) return;
    let cancelled = false;
    const load = () =>
      apiGet<T>(path)
        .then((d) => !cancelled && (setData(d), setError(null)))
        .catch((e: Error) => !cancelled && setError(e.message));
    load();
    const t = refreshMs > 0 ? window.setInterval(load, refreshMs) : 0;
    return () => {
      cancelled = true;
      if (t) window.clearInterval(t);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [path, ...deps]);
  return { data, error };
}

// ---------- 1. Mbulimi ----------
function CoverageView() {
  const { network } = useApp();
  const [metric, setMetric] = useState<Metric>('rsrp');
  const [device, setDevice] = useState<RadioDevice>('obu');
  const cells = useFetch<RadioCellsInfo>('/api/radio/cells');
  const cov = useFetch<RadioCoverage>(`/api/radio/coverage?step=300&device=${device}`, [device]);
  const live = useFetch<RadioBusesResponse>(`/api/radio/buses?device=${device}`, [device], 3000);
  const sum = useFetch<RadioNetworkSummary>(`/api/radio/network-summary?device=${device}`, [device]);
  const o = sum.data?.overall;

  const dLat = cov.data ? cov.data.stepM / 111_320 : 0;
  const dLng = cov.data ? cov.data.stepM / (111_320 * Math.cos(((cov.data.bounds.south + cov.data.bounds.north) / 2) * (Math.PI / 180))) : 0;
  const legend = metric === 'rsrp' ? RSRP_LEGEND : SINR_LEGEND;

  return (
    <>
      <p className="muted small mb-s">
        Rrjeti i propozuar ka {cells.data?.sites.length ?? '…'} stacione bazë 5G në bandën {cells.data?.band ?? 'n78 (3.5 GHz)'} me 100 MHz.
        Harta tregon sa i fortë pritet të jetë sinjali në çdo pjesë të qytetit. Është vlerësim me model, jo matje në terren.
      </p>
      <div className="card mb">
        <Segmented<Metric> value={metric} onChange={setMetric} compact options={[{ value: 'rsrp', label: 'Fuqia e sinjalit (RSRP)' }, { value: 'sinr', label: 'Cilësia (SINR)' }]} />
        <Segmented<RadioDevice> value={device} onChange={setDevice} compact options={DEVICE_OPTIONS} />
        <div className="radio-map">
          {!cov.data ? (
            <div className="center-fill"><Spinner /></div>
          ) : (
            <MapContainer center={PRISHTINA} zoom={12} className="map-inline" preferCanvas zoomControl={false} scrollWheelZoom={false}>
              <TileLayer attribution="&copy; OpenStreetMap" url="https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png" />
              {cov.data.cells.map((c, i) => (
                <Rectangle
                  key={i}
                  bounds={[[c[0], c[1]], [c[0] + dLat, c[1] + dLng]]}
                  pathOptions={{ stroke: false, fillColor: metric === 'rsrp' ? rsrpColor(c[2]) : sinrColor(c[3]), fillOpacity: 0.5 }}
                />
              ))}
              {network?.lines.map((l) => (
                <Polyline key={l.id} positions={l.path} pathOptions={{ color: l.color, weight: 3, opacity: 0.9 }} />
              ))}
              {cells.data?.sites.map((s) => (
                <CircleMarker key={s.id} center={[s.lat, s.lng]} radius={7} pathOptions={{ color: '#111827', weight: 3, fillColor: '#fff', fillOpacity: 1 }}>
                  <MapTooltip permanent direction="top" offset={[0, -6]}>{s.id}</MapTooltip>
                </CircleMarker>
              ))}
            </MapContainer>
          )}
        </div>
        <div className="legend-row small">
          {legend.map((l) => (
            <span key={l.t}><i className="lg" style={{ background: l.c }} /> {l.t}</span>
          ))}
        </div>
        <p className="muted small mt-s">Linjat e autobusëve janë vizatuar mbi hartë; rrathët e bardhë me kod (G01…) janë stacionet bazë.</p>
        {o && (
          <div className="kpis kpis-4 mt">
            <Kpi label="Mbulimi përgjatë linjave" value={`${fmt(o.coveragePct, 1)}%`} hint={`e ${fmt(o.totalLengthKm, 1)} km rrugë, RSRP mbi −110 dBm`} tone={o.coveragePct >= 95 ? 'ok' : o.coveragePct >= 80 ? 'warn' : 'bad'} />
            <Kpi label="Sinjal i mirë" value={`${fmt(o.goodPct, 1)}%`} hint="RSRP mbi −100 dBm" />
            <Kpi label="RSRP mesatare" value={`${fmt(o.avgRsrpDbm, 1)} dBm`} />
            <Kpi label="Shpejtësia për përdorues" value={`${fmt(o.avgPerUserMbps, 0)} Mbit/s`} hint="vlerësim, 20 përdorues në qelizë" />
          </div>
        )}
        <Glossary />
      </div>

      {sum.data && (
        <div className="card mb">
          <h3>Mbulimi sipas linjës</h3>
          <div className="table-wrap">
            <table className="table table-wrap-first">
              <thead><tr><th>Linja</th><th>Mbulimi</th><th>RSRP (dBm)</th><th>Mbit/s</th><th>Ndërrime</th></tr></thead>
              <tbody>
                {sum.data.lines.map((l) => (
                  <tr key={l.lineId}>
                    <td><span className="chip-dot" style={{ background: l.color, display: 'inline-block', marginRight: 6 }} />{l.number}</td>
                    <td className={l.summary.coveragePct >= 95 ? 'good' : 'badc'}>{fmt(l.summary.coveragePct, 0)}%</td>
                    <td>{fmt(l.summary.avgRsrpDbm, 0)}</td>
                    <td>{fmt(l.summary.avgPerUserMbps, 0)}</td>
                    <td>{l.summary.handovers}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="muted small">Vlera të kuqe tregojnë linja me pjesë ku sinjali nuk është i mjaftueshëm; aty mund të shtohet një stacion bazë.</p>
        </div>
      )}

      <div className="card">
        <div className="row-between">
          <h3>Autobusët tani në rrjetin radio</h3>
          <span className="muted small">{live.data?.handoversSinceStart ?? 0} handover që nga nisja</span>
        </div>
        <div className="table-wrap">
          <table className="table table-wrap-first">
            <thead><tr><th>Autobusi</th><th>Qeliza</th><th>RSRP (dBm)</th><th>SINR (dB)</th><th>Mbit/s</th></tr></thead>
            <tbody>
              {live.data?.buses.map((b) => (
                <tr key={b.busId}>
                  <td>{b.busId}</td>
                  <td>{b.cell}</td>
                  <td style={{ color: rsrpColor(b.rsrpDbm), fontWeight: 700 }}>{fmt(b.rsrpDbm, 1)}</td>
                  <td>{fmt(b.sinrDb, 1)}</td>
                  <td>{fmt(b.perUserMbps, 0)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </>
  );
}

// ---------- 2. Profili i linjës ----------
function LineView() {
  const { network } = useApp();
  const [lineId, setLineId] = useState('L4');
  const [device, setDevice] = useState<RadioDevice>('obu');
  const [users, setUsers] = useState<'5' | '20' | '50'>('20');
  const prof = useFetch<RadioProfileResponse>(`/api/radio/lines/${lineId}/profile?device=${device}&users=${users}`, [lineId, device, users]);
  const p = prof.data;
  const s = p?.summary;

  return (
    <>
      <p className="muted small mb-s">
        Zgjidh një linjë për të parë si ndryshon sinjali gjatë udhëtimit nga fillimi në fund. Vijat e ndërprera tregojnë ku bën handover autobusi.
      </p>
      <div className="chips-row mb-s">
        {network?.lines.map((l) => (
          <button key={l.id} className={`chip ${l.id === lineId ? 'active' : ''}`} onClick={() => setLineId(l.id)}>
            <span className="chip-dot" style={{ background: l.color }} /> {l.number}
          </button>
        ))}
      </div>
      <div className="card mb">
        <Segmented<RadioDevice> value={device} onChange={setDevice} compact options={DEVICE_OPTIONS} />
        <label className="field-label small">Sa përdorues aktivë ndajnë qelizën</label>
        <Segmented<'5' | '20' | '50'> value={users} onChange={setUsers} compact options={[{ value: '5', label: '5' }, { value: '20', label: '20' }, { value: '50', label: '50' }]} />
        {!p || !s ? (
          <div className="center-fill"><Spinner /></div>
        ) : (
          <>
            <div className="kpis kpis-4">
              <Kpi label="Mbulim i pranueshëm" value={`${fmt(s.coveragePct, 1)}%`} hint="gjatësia e linjës me RSRP mbi −110 dBm" tone={s.coveragePct >= 95 ? 'ok' : s.coveragePct >= 80 ? 'warn' : 'bad'} />
              <Kpi label="RSRP mesatare" value={`${fmt(s.avgRsrpDbm, 1)} dBm`} hint={`më e dobëta: ${fmt(s.minRsrpDbm, 1)} dBm`} />
              <Kpi label="SINR mesatare" value={`${fmt(s.avgSinrDb, 1)} dB`} />
              <Kpi label="Shpejtësia për përdorues" value={`${fmt(s.avgPerUserMbps, 0)} Mbit/s`} hint={`minimumi: ${fmt(s.minPerUserMbps, 0)} Mbit/s`} />
              <Kpi label="Handover" value={s.handovers} hint={`${fmt(s.handoversPerKm, 1)} për km`} />
              <Kpi label="Gjatësia e linjës" value={`${fmt(s.lengthKm, 2)} km`} />
            </div>
            <h4>Fuqia e sinjalit gjatë linjës (RSRP)</h4>
            <div className="chart">
              <ResponsiveContainer width="100%" height={200}>
                <LineChart data={p.points} margin={{ top: 8, right: 8, bottom: 0, left: -10 }}>
                  <CartesianGrid stroke="var(--grid)" vertical={false} />
                  <XAxis dataKey="distanceM" tick={axisTick} tickFormatter={(v) => `${(v / 1000).toFixed(1)}`} unit=" km" />
                  <YAxis domain={[-130, -30]} ticks={[-130, -110, -90, -70, -50, -30]} tick={axisTick} />
                  <Tooltip contentStyle={tooltipStyle} formatter={(v) => [`${v} dBm`, 'RSRP']} labelFormatter={(l) => `${(Number(l) / 1000).toFixed(2)} km nga fillimi`} />
                  <ReferenceLine y={-110} stroke="#dc2626" strokeDasharray="4 3" label={{ value: 'kufiri −110', fontSize: 10, fill: '#dc2626', position: 'insideBottomRight' }} />
                  <ReferenceLine y={-100} stroke="#eab308" strokeDasharray="4 3" />
                  {p.handovers.map((h) => (
                    <ReferenceLine key={h.distanceM} x={h.distanceM} stroke="var(--muted)" strokeDasharray="2 3" />
                  ))}
                  <Line type="monotone" dataKey="rsrpDbm" stroke="var(--c5g)" dot={false} strokeWidth={2} isAnimationActive={false} />
                </LineChart>
              </ResponsiveContainer>
            </div>
            <h4 className="mt">Shpejtësia e vlerësuar për një përdorues (Mbit/s)</h4>
            <div className="chart">
              <ResponsiveContainer width="100%" height={170}>
                <LineChart data={p.points} margin={{ top: 8, right: 8, bottom: 0, left: -10 }}>
                  <CartesianGrid stroke="var(--grid)" vertical={false} />
                  <XAxis dataKey="distanceM" tick={axisTick} tickFormatter={(v) => `${(v / 1000).toFixed(1)}`} unit=" km" />
                  <YAxis tick={axisTick} />
                  <Tooltip contentStyle={tooltipStyle} formatter={(v) => [`${v} Mbit/s`, 'Shpejtësia']} labelFormatter={(l) => `${(Number(l) / 1000).toFixed(2)} km nga fillimi`} />
                  <Line type="monotone" dataKey="perUserMbps" stroke="var(--primary-2)" dot={false} strokeWidth={2} isAnimationActive={false} />
                </LineChart>
              </ResponsiveContainer>
            </div>
            {p.handovers.length > 0 && (
              <>
                <h4 className="mt">Ndërrimet e stacionit bazë</h4>
                <ul className="mini-arrivals">
                  {p.handovers.map((h) => (
                    <li key={h.distanceM}>në {(h.distanceM / 1000).toFixed(2)} km: <b>{h.from}</b> → <b>{h.to}</b></li>
                  ))}
                </ul>
              </>
            )}
            {s.coveragePct < 95 && (
              <p className="small mt note-warn">
                Kjo linjë ka pjesë me sinjal të dobët ({fmt(100 - s.coveragePct, 1)}% e gjatësisë). Për ta përmirësuar mund të shtohet një stacion bazë në atë zonë.
              </p>
            )}
          </>
        )}
        <Glossary />
      </div>
    </>
  );
}

// ---------- 3. Slice-t dhe shërbimet ----------
function SlicesView() {
  const { data } = useFetch<RadioSlicesResponse>('/api/radio/slices');
  const { network } = useApp();
  if (!data) return <div className="center-fill"><Spinner /></div>;
  const sliceName = (id: string) => data.slices.find((s) => s.id === id)?.name.split(' – ')[0] ?? id;
  return (
    <>
      <p className="muted small mb-s">
        5G lejon që e njëjta rrjetë të ndahet në “feta” (network slices) me kërkesa të ndryshme. Aplikacioni i autobusëve përdor tre lloje: shpejtësi të lartë për udhëtarët,
        vonesë shumë të ulët për sigurinë, dhe shumë pajisje të vogla për sensorët.
      </p>
      {data.slices.map((s) => (
        <div className="card mb" key={s.id}>
          <div className="row-between">
            <h3>{s.name}</h3>
            <span className="tag tag-5G" style={{ whiteSpace: 'nowrap', flex: 'none' }}>SST {s.sst}</span>
          </div>
          <p className="small">{s.goal}.</p>
          <p className="muted small">Synimi: {s.ituTarget}.</p>
          <p className="muted small">Në këtë aplikacion: {s.use}.</p>
        </div>
      ))}
      <div className="card">
        <h3>Shërbimet e aplikacionit dhe cilësia që kërkojnë</h3>
        <div className="table-wrap">
          <table className="table table-wrap-first">
            <thead><tr><th>Shërbimi</th><th>5QI</th><th>Vonesa maks.</th><th>Ritmi</th></tr></thead>
            <tbody>
              {data.services.map((s) => (
                <tr key={s.id}>
                  <td>{s.name}<div className="muted small">{sliceName(s.sliceId)} · SST {s.sst}</div></td>
                  <td>{s.fiveQi}</td>
                  <td>{s.pdbMs} ms</td>
                  <td>{s.rateKbps >= 1000 ? `${fmt(s.rateKbps / 1000, 0)} Mbit/s` : `${s.rateKbps} kbit/s`}<div className="muted small">{s.direction}</div></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <p className="muted small">
          5QI është kodi i standardit 3GPP që përcakton cilësinë e shërbimit; “vonesa maks.” (PDB) është koha më e gjatë që lejohet për një paketë. UL = nga autobusi drejt rrjetit, DL = nga rrjeti drejt tij.
          {' '}Për telemetrinë: sistemi aktualisht dërgon mesazhe nga {network?.lines.length ?? 6} linja me rreth 1 mesazh në sekondë për autobus.
        </p>
        <p className="muted small">{data.note}</p>
      </div>
    </>
  );
}

// ---------- 4. Vonesa: 4G / 5G / MEC ----------
const ARCH_SHORT: Record<string, string> = { '4g-cloud': '4G + cloud', '5g-cloud': '5G + cloud', '5g-mec': '5G + MEC', '5g-urllc-mec': 'URLLC + MEC' };
function LatencyView() {
  const [cloud, setCloud] = useState(30);
  const { data } = useFetch<RadioLatencyResponse>(`/api/radio/latency?cloudMs=${cloud}`, [cloud]);
  const bars = data?.architectures.map((a) => ({
    name: a.name, Radio: a.radioMs, Transporti: a.transportMs, 'Interneti drejt cloud-it': a.internetMs, 'Përpunimi': a.processingMs,
  }));
  return (
    <>
      <p className="muted small mb-s">
        Krahasim i kohës që duhet që një kërkesë të shkojë nga autobusi te serveri dhe të kthehet (RTT) në katër arkitektura. Këtu duket pse përdoret
        përpunimi në skaj (MEC): serveri vendoset afër stacionit bazë dhe trafiku nuk shkon larg te cloud-i.
      </p>
      <div className="card mb">
        <label className="field-label small">Largësia e cloud-it nga qyteti (RTT): <b>{cloud} ms</b></label>
        <input type="range" min={10} max={120} step={5} value={cloud} onChange={(e) => setCloud(Number(e.target.value))} className="range" />
        {!data || !bars ? (
          <div className="center-fill"><Spinner /></div>
        ) : (
          <>
            <div className="chart">
              <ResponsiveContainer width="100%" height={230}>
                <BarChart data={bars} layout="vertical" margin={{ top: 8, right: 12, bottom: 0, left: 0 }}>
                  <CartesianGrid stroke="var(--grid)" horizontal={false} />
                  <XAxis type="number" tick={axisTick} unit=" ms" />
                  <YAxis type="category" dataKey="name" width={118} tick={{ fontSize: 10, fill: 'var(--muted)' }} />
                  <Tooltip contentStyle={tooltipStyle} formatter={(v) => `${v} ms`} />
                  <Legend wrapperStyle={{ fontSize: 11 }} />
                  <Bar dataKey="Radio" stackId="a" fill="#6366f1" />
                  <Bar dataKey="Transporti" stackId="a" fill="#0ea5e9" />
                  <Bar dataKey="Interneti drejt cloud-it" stackId="a" fill="#f59e0b" />
                  <Bar dataKey="Përpunimi" stackId="a" fill="#10b981" />
                </BarChart>
              </ResponsiveContainer>
            </div>
            <div className="kpis kpis-4 mt">
              {data.architectures.map((a) => (
                <Kpi key={a.id} label={a.name} value={`${fmt(a.totalRttMs, a.totalRttMs < 10 ? 1 : 0)} ms`} hint="RTT i plotë" />
              ))}
            </div>
          </>
        )}
      </div>

      {data && (
        <div className="card">
          <h3>Cili shërbim e përballon çdo arkitekturë?</h3>
          <div className="table-wrap">
            <table className="table table-wrap-first">
              <thead>
                <tr><th>Shërbimi</th>{data.architectures.map((a) => <th key={a.id}>{ARCH_SHORT[a.id] ?? a.name}</th>)}</tr>
              </thead>
              <tbody>
                {data.services.map((s) => (
                  <tr key={s.id}>
                    <td>{s.name}<div className="muted small">RTT deri {s.requiredRttMs} ms</div></td>
                    {data.architectures.map((a) => (
                      <td key={a.id} className={s.meets[a.id] ? 'good' : 'badc'} aria-label={s.meets[a.id] ? 'po' : 'jo'}>{s.meets[a.id] ? '✓' : '✗'}</td>
                    ))}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="muted small">
            ✓ = arkitektura e përmbush kërkesën, ✗ = nuk e përmbush. Rregulli: RTT-ja duhet të jetë deri në dyfishin e kohës maksimale të lejuar për një paketë (PDB). {data.note}
          </p>
        </div>
      )}
    </>
  );
}

// ---------- 5. Llogaritësi i buxhetit të lidhjes ----------
interface CalcForm { distanceM: number; frequencyGhz: number; txPowerDbm: number; antennaGainDbi: number; bandwidthMhz: number; noiseFigureDb: number; bsHeightM: number; ueHeightM: number; extraLossDb: number; users: number }
const CALC_DEFAULT: CalcForm = { distanceM: 500, frequencyGhz: 3.5, txPowerDbm: 53, antennaGainDbi: 15, bandwidthMhz: 100, noiseFigureDb: 7, bsHeightM: 25, ueHeightM: 1.5, extraLossDb: 0, users: 20 };
const CALC_FIELDS: { key: keyof CalcForm; label: string; step: number }[] = [
  { key: 'distanceM', label: 'Distanca nga stacioni bazë (m)', step: 50 },
  { key: 'frequencyGhz', label: 'Frekuenca (GHz)', step: 0.1 },
  { key: 'txPowerDbm', label: 'Fuqia e transmetimit (dBm)', step: 1 },
  { key: 'antennaGainDbi', label: 'Përfitimi i antenës (dBi)', step: 1 },
  { key: 'bandwidthMhz', label: 'Gjerësia e bandës (MHz)', step: 10 },
  { key: 'noiseFigureDb', label: 'Zhurma e pajisjes (dB)', step: 1 },
  { key: 'bsHeightM', label: 'Lartësia e antenës bazë (m)', step: 1 },
  { key: 'ueHeightM', label: 'Lartësia e pajisjes (m)', step: 0.5 },
  { key: 'extraLossDb', label: 'Humbje shtesë, p.sh. trupi i mjetit (dB)', step: 1 },
  { key: 'users', label: 'Përdorues aktivë në qelizë', step: 5 },
];

function CalcView() {
  const [form, setForm] = useState<CalcForm>(CALC_DEFAULT);
  const [res, setRes] = useState<LinkBudgetResult | null>(null);
  const [err, setErr] = useState<string | null>(null);

  useEffect(() => {
    const t = window.setTimeout(() => {
      apiSend<LinkBudgetResult>('POST', '/api/radio/link-budget', form)
        .then((r) => (setRes(r), setErr(null)))
        .catch((e: Error) => setErr(e.message));
    }, 250);
    return () => window.clearTimeout(t);
  }, [form]);

  return (
    <>
      <p className="muted small mb-s">
        Ndrysho vlerat dhe shiko menjëherë sa i fortë është sinjali dhe sa e shpejtë pritet të jetë lidhja. Llogaritja përdor modelin 3GPP TR 38.901 (UMa) dhe nuk përfshin ndërhyrjen nga stacionet e tjera.
      </p>
      <div className="card mb">
        <div className="form-grid two">
          {CALC_FIELDS.map((f) => (
            <label key={f.key}>
              <span>{f.label}</span>
              <input className="input" type="number" step={f.step} value={form[f.key]} onChange={(e) => setForm({ ...form, [f.key]: Number(e.target.value) })} />
            </label>
          ))}
        </div>
        <button className="btn btn-ghost mt-s" onClick={() => setForm(CALC_DEFAULT)}>Kthe vlerat fillestare</button>
      </div>
      <div className="card">
        <h3>Rezultati</h3>
        {err && <p className="small note-warn">{err}</p>}
        {res && !err && (
          <>
            <div className="kpis kpis-4">
              <Kpi label="Humbja e rrugës" value={`${fmt(res.pathLossDb, 1)} dB`} />
              <Kpi label="Sinjali i marrë (RSRP)" value={`${fmt(res.rsrpDbm, 1)} dBm`} hint={res.quality} tone={res.rsrpDbm >= -100 ? 'ok' : res.rsrpDbm >= -110 ? 'warn' : 'bad'} />
              <Kpi label="Raporti sinjal/zhurmë" value={`${fmt(res.snrDb, 1)} dB`} />
              <Kpi label="Shpejtësia maksimale" value={`${fmt(res.peakMbps, 0)} Mbit/s`} hint={`${res.layers} shtresa MIMO`} />
              <Kpi label="Shpejtësia për përdorues" value={`${fmt(res.perUserMbps, 0)} Mbit/s`} />
              <Kpi label="Efikasiteti spektral" value={fmt(res.spectralEfficiency, 2)} hint="bit/s/Hz" />
            </div>
            <p className="muted small">
              Formula: RSRP = fuqia për element burimi + përfitimi i antenës − humbja e rrugës − humbjet shtesë. Shpejtësia vlerësohet nga SNR (formula e Shannon-it me humbje praktike 25% dhe 74% të kohës për downlink).
            </p>
          </>
        )}
      </div>
    </>
  );
}

export function RadioPage() {
  const [view, setView] = useState<View>('coverage');
  return (
    <div className="page">
      <h2 className="mb-s">Rrjeti 5G: mbulimi, slice-t dhe vonesa</h2>
      <Segmented<View>
        value={view}
        onChange={setView}
        compact
        options={[
          { value: 'coverage', label: 'Mbulimi' },
          { value: 'line', label: 'Linja' },
          { value: 'slices', label: 'Slice' },
          { value: 'latency', label: 'Vonesa' },
          { value: 'calc', label: 'Llogaritje' },
        ]}
      />
      {view === 'coverage' && <CoverageView />}
      {view === 'line' && <LineView />}
      {view === 'slices' && <SlicesView />}
      {view === 'latency' && <LatencyView />}
      {view === 'calc' && <CalcView />}
    </div>
  );
}
