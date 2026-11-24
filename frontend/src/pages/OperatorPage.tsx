import { useEffect, useState } from 'react';
import { CartesianGrid, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { ApiError, apiGet, apiSend, getAuthToken, login, logout } from '../api/client';
import type { AnalyticsSummary, TrendPoint } from '../api/types';
import { Empty, Kpi, LineChip, Spinner } from '../components/ui';
import { useApp } from '../context/AppContext';
import { formatClock, fmt, STATUS_LABEL } from '../utils/format';

/** Paneli i operatorit kërkon hyrje (JWT). Pa token shfaqet forma e hyrjes. */
export function OperatorPage() {
  const [authed, setAuthed] = useState(() => !!getAuthToken());
  if (!authed) return <LoginForm onSuccess={() => setAuthed(true)} />;
  return (
    <OperatorDashboard
      onLogout={() => {
        logout();
        setAuthed(false);
      }}
    />
  );
}

function LoginForm({ onSuccess }: { onSuccess: () => void }) {
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await login(username.trim(), password);
      onSuccess();
    } catch (err) {
      setError((err as Error).message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="page">
      <h2 className="mb-s">Hyrje për operatorin</h2>
      <form className="card form-grid" onSubmit={submit}>
        <p className="muted small span-2">Paneli analitik dhe simulimi i incidenteve janë të rezervuara për operatorët.</p>
        <label className="span-2">
          Emri i përdoruesit
          <input className="input" autoComplete="username" value={username} onChange={(e) => setUsername(e.target.value)} required />
        </label>
        <label className="span-2">
          Fjalëkalimi
          <input className="input" type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} required />
        </label>
        {error && <p className="small span-2" role="alert" style={{ color: 'var(--bad)' }}>{error}</p>}
        <button className="btn btn-primary span-2" type="submit" disabled={busy}>
          {busy ? 'Duke hyrë…' : 'Hyr'}
        </button>
      </form>
    </div>
  );
}

function OperatorDashboard({ onLogout }: { onLogout: () => void }) {
  const { alerts, lastUpdated, pushToast, network } = useApp();
  const handleAuth = (e: unknown) => {
    if (e instanceof ApiError && e.status === 401) {
      pushToast('Sesioni skadoi. Hyr përsëri.', 'warn');
      onLogout();
      return true;
    }
    return false;
  };
  const [summary, setSummary] = useState<AnalyticsSummary | null>(null);
  const [trend, setTrend] = useState<TrendPoint[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [incidentLine, setIncidentLine] = useState('L4');

  useEffect(() => {
    apiGet<AnalyticsSummary>('/api/analytics/summary')
      .then((s) => (setSummary(s), setError(null)))
      .catch((e: Error) => {
        if (!handleAuth(e)) setError(e.message);
      });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [lastUpdated]);

  useEffect(() => {
    const load = () => apiGet<TrendPoint[]>('/api/analytics/trend').then(setTrend).catch((e) => void handleAuth(e));
    load();
    const t = window.setInterval(load, 30_000);
    return () => window.clearInterval(t);
  }, []);

  const trigger = async () => {
    try {
      const r = await apiSend<{ affectedBuses: number }>('POST', '/api/sim/incident', { lineId: incidentLine, seconds: 300 });
      pushToast(`Bllokadë e simuluar: ${r.affectedBuses} autobusë në linjën ${network?.lines.find((l) => l.id === incidentLine)?.number}.`, 'warn');
    } catch (e) {
      if (!handleAuth(e)) pushToast(`Gabim: ${(e as Error).message}`, 'bad');
    }
  };
  const clear = async () => {
    try {
      await apiSend('POST', '/api/sim/clear');
      pushToast('Trafiku u normalizua.', 'ok');
    } catch (e) {
      if (!handleAuth(e)) pushToast(`Gabim: ${(e as Error).message}`, 'bad');
    }
  };

  if (error && !summary) return <Empty>Nuk u ngarkuan të dhënat ({error}).</Empty>;
  if (!summary) return <div className="center-fill"><Spinner /></div>;

  const dist = summary.statusDistribution;
  const total = Math.max(1, summary.activeBuses);
  const trendData = trend.map((p) => ({ t: formatClock(p.time), delay: Math.round(p.avgDelaySeconds), onTime: p.onTimePct }));

  return (
    <div className="page">
      <div className="row gap-s wrap mb-s" style={{ justifyContent: 'space-between' }}>
        <h2>Përmbledhje analitike</h2>
        <button className="btn btn-ghost" onClick={onLogout}>
          Dil
        </button>
      </div>
      <div className="kpis">
        <Kpi label="Autobusë aktivë" value={summary.activeBuses} />
        <Kpi label="Vonesa mesatare" value={`${fmt(summary.avgDelaySeconds / 60, 1)} min`} tone={summary.avgDelaySeconds > 300 ? 'bad' : summary.avgDelaySeconds > 60 ? 'warn' : 'ok'} />
        <Kpi label="Në kohë" value={`${fmt(summary.onTimePct)}%`} tone={summary.onTimePct >= 80 ? 'ok' : summary.onTimePct >= 50 ? 'warn' : 'bad'} />
        <Kpi label="Ngarkesa mesatare" value={`${fmt(summary.avgOccupancyPct)}%`} hint="APC – Hella Aglaia" />
        <Kpi label="Hyrje sot" value={fmt(summary.boardingsToday)} hint="pasagjerë të numëruar" />
      </div>

      <div className="card mb">
        <h3>Shpërndarja e statusit</h3>
        <div className="stacked" role="img" aria-label="Shpërndarja e statusit të autobusëve">
          {(['on-time', 'delayed', 'traffic-jam'] as const).map((k) =>
            dist[k] > 0 ? <div key={k} className={`seg seg-${k}`} style={{ width: `${(100 * dist[k]) / total}%` }} title={`${STATUS_LABEL[k]}: ${dist[k]}`} /> : null,
          )}
        </div>
        <div className="legend-row">
          {(['on-time', 'delayed', 'traffic-jam'] as const).map((k) => (
            <span key={k}>
              <i className={`lg lg-${k === 'on-time' ? 'ok' : k === 'delayed' ? 'warn' : 'bad'}`} />
              {STATUS_LABEL[k]}: <b>{dist[k]}</b>
            </span>
          ))}
        </div>
      </div>

      <div className="card mb">
        <h3>Trendi (2 orët e fundit)</h3>
        {trendData.length < 2 ? (
          <p className="muted small">Të dhënat e trendit mblidhen çdo 30 sekonda…</p>
        ) : (
          <div className="chart">
            <ResponsiveContainer width="100%" height={200}>
              <LineChart data={trendData} margin={{ top: 8, right: 8, bottom: 0, left: -18 }}>
                <CartesianGrid stroke="var(--grid)" vertical={false} />
                <XAxis dataKey="t" tick={{ fontSize: 11, fill: 'var(--muted)' }} minTickGap={30} />
                <YAxis yAxisId="d" tick={{ fontSize: 11, fill: 'var(--muted)' }} />
                <YAxis yAxisId="p" orientation="right" domain={[0, 100]} hide />
                <Tooltip contentStyle={{ background: 'var(--card)', border: '1px solid var(--border)', borderRadius: 8 }} />
                <Line yAxisId="d" type="monotone" dataKey="delay" name="Vonesa mes. (s)" stroke="var(--warn)" dot={false} strokeWidth={2} isAnimationActive={false} />
                <Line yAxisId="p" type="monotone" dataKey="onTime" name="Në kohë (%)" stroke="var(--ok)" dot={false} strokeWidth={2} isAnimationActive={false} />
              </LineChart>
            </ResponsiveContainer>
          </div>
        )}
      </div>

      <div className="card mb">
        <h3>Sipas linjave</h3>
        <div className="table-wrap">
          <table className="table">
            <thead>
              <tr>
                <th>Linja</th>
                <th>Aktivë</th>
                <th>Vonesa mes.</th>
                <th>Max</th>
                <th>Ngarkesa</th>
                <th>Hyrje</th>
                <th>Statusi</th>
              </tr>
            </thead>
            <tbody>
              {summary.lines.map((l) => (
                <tr key={l.lineId}>
                  <td>
                    <span className="row gap-xs">
                      <LineChip number={l.number} color={l.color} size="sm" />
                      <span className="small muted ellipsis">{l.name}</span>
                    </span>
                  </td>
                  <td>{l.activeBuses}</td>
                  <td>{fmt(l.avgDelaySeconds / 60, 1)}′</td>
                  <td>{fmt(l.maxDelaySeconds / 60, 1)}′</td>
                  <td>{fmt(l.avgOccupancyPct)}%</td>
                  <td>{l.boardingsToday}</td>
                  <td className="nowrap">
                    <span className="mini ok">{l.onTime}</span>
                    <span className="mini warn">{l.delayed}</span>
                    <span className="mini bad">{l.trafficJam}</span>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      <div className="card mb">
        <h3>Simulim incidenti (demo)</h3>
        <p className="muted small">Shkakton bllokadë trafiku 5 min në një linjë për të demonstruar ndryshimin automatik të statusit dhe njoftimet në kohë reale.</p>
        <div className="row gap-s wrap">
          <select className="input select" value={incidentLine} onChange={(e) => setIncidentLine(e.target.value)} aria-label="Linja">
            {network?.lines.map((l) => (
              <option key={l.id} value={l.id}>
                Linja {l.number} – {l.from} → {l.to}
              </option>
            ))}
          </select>
          <button className="btn btn-warn" onClick={trigger}>
            Shkakto bllokadë
          </button>
          <button className="btn btn-ghost" onClick={clear}>
            Normalizo
          </button>
        </div>
      </div>

      <div className="card">
        <h3>Njoftimet e fundit</h3>
        {alerts.length === 0 ? (
          <p className="muted small">Asnjë ndryshim statusi që nga hapja e aplikacionit.</p>
        ) : (
          <ul className="alerts">
            {alerts.slice(0, 15).map((a) => (
              <li key={a.id} className={`alert alert-${a.to}`}>
                <span className="muted small">{formatClock(a.timestamp)}</span> {a.message}
              </li>
            ))}
          </ul>
        )}
      </div>
    </div>
  );
}
