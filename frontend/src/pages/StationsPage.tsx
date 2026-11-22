import { useMemo, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ArrivalsList } from '../components/ArrivalsList';
import { Empty, LineChip, Spinner } from '../components/ui';
import { useApp } from '../context/AppContext';
import { formatDistance, haversine } from '../utils/format';

function normalize(s: string) {
  return s.toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '');
}

export function StationsPage() {
  const { network, favorites, toggleFavoriteStation, pushToast } = useApp();
  const [q, setQ] = useState('');
  const [me, setMe] = useState<{ lat: number; lng: number } | null>(null);
  const [locating, setLocating] = useState(false);

  const list = useMemo(() => {
    if (!network) return [];
    const nq = normalize(q.trim());
    return network.stations
      .filter((s) => !nq || normalize(s.name).includes(nq))
      .map((s) => ({
        ...s,
        lines: network.lines.filter((l) => l.stationIds.includes(s.id)),
        distance: me ? haversine(me.lat, me.lng, s.lat, s.lng) : null,
        fav: favorites.stations.includes(s.id),
      }))
      .sort((a, b) => Number(b.fav) - Number(a.fav) || (a.distance ?? 0) - (b.distance ?? 0) || a.name.localeCompare(b.name, 'sq'));
  }, [network, q, me, favorites.stations]);

  const nearMe = () => {
    if (!navigator.geolocation) return pushToast('Gjeolokacioni nuk mbështetet.', 'warn');
    setLocating(true);
    navigator.geolocation.getCurrentPosition(
      (p) => {
        setMe({ lat: p.coords.latitude, lng: p.coords.longitude });
        setLocating(false);
      },
      () => {
        setLocating(false);
        pushToast('Nuk u mor vendndodhja (në telefon kërkohet HTTPS dhe leje).', 'warn');
      },
      { enableHighAccuracy: true, timeout: 10_000 },
    );
  };

  if (!network) return <div className="center-fill"><Spinner /></div>;

  return (
    <div className="page">
      <div className="search-row">
        <input className="input" type="search" placeholder="Kërko stacionin…" value={q} onChange={(e) => setQ(e.target.value)} aria-label="Kërko stacionin" />
        <button className="btn btn-ghost" onClick={nearMe} disabled={locating}>
          {locating ? '…' : '◎ Afër meje'}
        </button>
      </div>

      {list.length === 0 ? (
        <Empty>Asnjë stacion me emrin "{q}".</Empty>
      ) : (
        <ul className="list">
          {list.map((s) => (
            <li key={s.id} className="list-item">
              <Link to={`/stations/${s.id}`} className="list-link">
                <div className="list-title">{s.name}</div>
                <div className="row gap-xs wrap">
                  {s.lines.map((l) => (
                    <LineChip key={l.id} number={l.number} color={l.color} size="sm" />
                  ))}
                  {s.distance != null && <span className="muted small">· {formatDistance(s.distance)}</span>}
                </div>
              </Link>
              <button
                className={`star ${s.fav ? 'on' : ''}`}
                onClick={() => toggleFavoriteStation(s.id)}
                aria-label={s.fav ? 'Hiq nga të preferuarat' : 'Shto te të preferuarat'}
              >
                {s.fav ? '★' : '☆'}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

export function StationDetailPage() {
  const { id = '' } = useParams();
  const navigate = useNavigate();
  const { stationsById, network, favorites, toggleFavoriteStation } = useApp();
  const station = stationsById[id];

  if (!network) return <div className="center-fill"><Spinner /></div>;
  if (!station) return <Empty>Stacioni nuk u gjet.</Empty>;

  const lines = network.lines.filter((l) => l.stationIds.includes(id));
  const fav = favorites.stations.includes(id);

  return (
    <div className="page">
      <div className="page-head">
        <button className="icon-btn" onClick={() => navigate(-1)} aria-label="Kthehu">
          ←
        </button>
        <h2 className="grow">{station.name}</h2>
        <button className={`star ${fav ? 'on' : ''}`} onClick={() => toggleFavoriteStation(id)} aria-label="Preferuar">
          {fav ? '★' : '☆'}
        </button>
      </div>
      <div className="row gap-xs wrap mb">
        {lines.map((l) => (
          <span key={l.id} className="row gap-xs small">
            <LineChip number={l.number} color={l.color} size="sm" /> {l.from} ⇄ {l.to}
          </span>
        ))}
      </div>
      <div className="row-between mb">
        <h3>Mbërritjet</h3>
        <Link className="link" to={`/?station=${id}`}>
          Shiko në hartë →
        </Link>
      </div>
      <ArrivalsList stationId={id} />
      <p className="muted small mt">ETA llogaritet nga distanca përgjatë rrugës (Haversine) dhe shpejtësia mesatare e autobusit. Rifreskohet automatikisht.</p>
    </div>
  );
}
