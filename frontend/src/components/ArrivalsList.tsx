import { useApp } from '../context/AppContext';
import { useArrivals } from '../hooks/useArrivals';
import { formatClock, formatDelay, formatEta } from '../utils/format';
import { Empty, LineChip, OccupancyBar, Spinner, StatusBadge } from './ui';

export function ArrivalsList({ stationId, max }: { stationId: string; max?: number }) {
  const { arrivals, error } = useArrivals(stationId);
  const { watches, addWatch, removeWatch, notificationsEnabled, enableNotifications, pushToast } = useApp();

  if (error && !arrivals) return <Empty>Nuk u ngarkuan mbërritjet ({error}).</Empty>;
  if (!arrivals) return <Spinner />;
  if (arrivals.length === 0) return <Empty>Asnjë autobus nuk po afrohet tani në këtë stacion.</Empty>;

  return (
    <ul className="arrivals">
      {arrivals.slice(0, max ?? arrivals.length).map((a) => {
        const watching = watches.some((w) => w.stationId === stationId && w.busId === a.busId);
        return (
          <li key={a.busId} className="arrival">
            <LineChip number={a.lineNumber} color={a.lineColor} size="lg" />
            <div className="arrival-main">
              <div className="arrival-dest">→ {a.destination}</div>
              <div className="arrival-meta">
                <StatusBadge status={a.status} />
                <span className="muted">
                  {formatClock(a.estimatedArrival)}
                  {a.delaySeconds >= 60 && <> · plan {formatClock(a.scheduledArrival)} ({formatDelay(a.delaySeconds)})</>}
                </span>
              </div>
              <OccupancyBar pct={a.occupancyPct} />
            </div>
            <div className="arrival-side">
              <div className={`eta ${a.etaSeconds < 45 ? 'eta-now' : ''}`}>{formatEta(a.etaSeconds)}</div>
              {a.etaSeconds > 180 && (
                <button
                  className={`bell ${watching ? 'on' : ''}`}
                  aria-label={watching ? 'Anulo njoftimin' : 'Më njofto 3 min para'}
                  title={watching ? 'Anulo njoftimin' : 'Më njofto 3 min para mbërritjes'}
                  onClick={async () => {
                    if (watching) {
                      removeWatch(stationId, a.busId);
                      return;
                    }
                    if (!notificationsEnabled) await enableNotifications();
                    addWatch({ stationId, busId: a.busId, lineNumber: a.lineNumber, minutes: 3 });
                    pushToast(`Do njoftoheni kur linja ${a.lineNumber} të jetë 3 min larg.`, 'info');
                  }}
                >
                  {watching ? '🔔' : '🔕'}
                </button>
              )}
            </div>
          </li>
        );
      })}
    </ul>
  );
}
