import type { Bus } from '../api/types';
import { useApp } from '../context/AppContext';
import { formatAgo, formatDelay, formatEta } from '../utils/format';
import { OccupancyBar, StatusBadge } from './ui';

export function BusDetails({ bus }: { bus: Bus }) {
  const { linesById } = useApp();
  const line = linesById[bus.lineId];
  const age = Date.now() - new Date(bus.lastUpdated).getTime();

  return (
    <div className="bus-details">
      <div className="row-between">
        <div>
          <div className="big">→ {bus.destination}</div>
          <div className="muted">{line ? `${line.from} ⇄ ${line.to}` : bus.lineId} · Autobusi {bus.id}</div>
        </div>
        <StatusBadge status={bus.status} />
      </div>

      <div className="progress" aria-label={`Progresi i udhëtimit ${bus.progressPct}%`}>
        <div className="progress-fill" style={{ width: `${bus.progressPct}%`, background: line?.color }} />
      </div>

      <dl className="facts">
        <div>
          <dt>Stacioni i radhës</dt>
          <dd>{bus.nextStationName ?? '–'}</dd>
        </div>
        <div>
          <dt>ETA</dt>
          <dd>{formatEta(bus.nextStationEtaSeconds)}</dd>
        </div>
        <div>
          <dt>Shpejtësia</dt>
          <dd>{Math.round(bus.speedKmh)} km/h</dd>
        </div>
        <div>
          <dt>Mesatarja</dt>
          <dd>{Math.round(bus.avgSpeedKmh)} km/h</dd>
        </div>
        <div>
          <dt>Vonesa</dt>
          <dd>{formatDelay(bus.delaySeconds)}</dd>
        </div>
        <div>
          <dt>Pasagjerë</dt>
          <dd>
            {bus.passengers}/{bus.capacity}
          </dd>
        </div>
      </dl>
      <OccupancyBar pct={bus.occupancyPct} />
      <p className="muted small">
        Përditësuar {formatAgo(age)} · burimi: {bus.simulated ? 'OBU e simuluar' : 'OBU (telemetri reale)'}
      </p>
    </div>
  );
}
