import L from 'leaflet';
import { useEffect, useMemo, useRef, useState } from 'react';
import { CircleMarker, MapContainer, Marker, Polyline, TileLayer, useMap, useMapEvents } from 'react-leaflet';
import { useSearchParams } from 'react-router-dom';
import type { Bus } from '../api/types';
import { ArrivalsList } from '../components/ArrivalsList';
import { BusDetails } from '../components/BusDetails';
import { LineChip, Sheet, Spinner } from '../components/ui';
import { useApp } from '../context/AppContext';

const PRISHTINA: [number, number] = [42.6605, 21.1655];

const iconCache = new Map<string, L.DivIcon>();
function busIcon(bus: Bus, color: string, selected: boolean) {
  const key = `${bus.lineNumber}|${color}|${bus.status}|${selected}|${Math.round(bus.heading / 15)}`;
  let icon = iconCache.get(key);
  if (!icon) {
    icon = L.divIcon({
      className: 'bus-marker-wrap',
      html: `<div class="bus-marker status-${bus.status}${selected ? ' selected' : ''}" style="--line:${color}">
               <span class="bus-arrow" style="transform: rotate(${bus.heading}deg)"></span>
               <span class="bus-num">${bus.lineNumber}</span>
             </div>`,
      iconSize: [34, 34],
      iconAnchor: [17, 17],
    });
    iconCache.set(key, icon);
  }
  return icon;
}

/** Çaktivizon animacionin e lëvizjes së autobusëve gjatë zoom-it (shmang "rrëshqitjen" e markerëve). */
function ZoomAnimationGuard() {
  const map = useMap();
  useMapEvents({
    zoomstart: () => map.getContainer().classList.add('zooming'),
    zoomend: () => window.setTimeout(() => map.getContainer().classList.remove('zooming'), 50),
  });
  return null;
}

function FlyTo({ target }: { target: [number, number] | null }) {
  const map = useMap();
  useEffect(() => {
    if (target) map.flyTo(target, Math.max(map.getZoom(), 15), { duration: 0.6 });
  }, [map, target]);
  return null;
}

export function MapPage() {
  const { network, buses, linesById, stationsById, pushToast } = useApp();
  const [params, setParams] = useSearchParams();
  const [lineFilter, setLineFilter] = useState<string | null>(null);
  const [selectedBus, setSelectedBus] = useState<string | null>(null);
  const [me, setMe] = useState<[number, number] | null>(null);
  const [flyTarget, setFlyTarget] = useState<[number, number] | null>(null);
  const selectedStation = params.get('station');
  const didFly = useRef<string | null>(null);

  useEffect(() => {
    if (selectedStation && stationsById[selectedStation] && didFly.current !== selectedStation) {
      didFly.current = selectedStation;
      const s = stationsById[selectedStation];
      setFlyTarget([s.lat, s.lng]);
    }
  }, [selectedStation, stationsById]);

  const visibleBuses = useMemo(() => buses.filter((b) => !lineFilter || b.lineId === lineFilter), [buses, lineFilter]);
  const bus = selectedBus ? buses.find((b) => b.id === selectedBus) : undefined;
  const station = selectedStation ? stationsById[selectedStation] : undefined;

  const locate = () => {
    if (!navigator.geolocation) return pushToast('Gjeolokacioni nuk mbështetet.', 'warn');
    navigator.geolocation.getCurrentPosition(
      (p) => {
        const pos: [number, number] = [p.coords.latitude, p.coords.longitude];
        setMe(pos);
        setFlyTarget(pos);
      },
      () => pushToast('Nuk u mor vendndodhja. Kontrolloni lejet (kërkohet HTTPS në telefon).', 'warn'),
      { enableHighAccuracy: true, timeout: 10_000 },
    );
  };

  if (!network) return <div className="center-fill"><Spinner /></div>;

  return (
    <div className="map-page">
      <div className="map-chips" role="toolbar" aria-label="Filtro linjat">
        <button className={`chip ${lineFilter === null ? 'active' : ''}`} onClick={() => setLineFilter(null)}>
          Të gjitha
        </button>
        {network.lines.map((l) => (
          <button
            key={l.id}
            className={`chip ${lineFilter === l.id ? 'active' : ''}`}
            onClick={() => setLineFilter(lineFilter === l.id ? null : l.id)}
            style={{ ['--chip' as string]: l.color }}
          >
            <span className="chip-dot" style={{ background: l.color }} />
            {l.number}
          </button>
        ))}
      </div>

      <MapContainer center={PRISHTINA} zoom={14} className="map" zoomControl={false} attributionControl>
        <TileLayer
          attribution='&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>'
          url="https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png"
          maxZoom={19}
        />
        <ZoomAnimationGuard />
        <FlyTo target={flyTarget} />

        {network.lines
          .filter((l) => !lineFilter || l.id === lineFilter)
          .map((l) => (
            <Polyline key={l.id} positions={l.path} pathOptions={{ color: l.color, weight: lineFilter ? 6 : 4, opacity: 0.75 }} />
          ))}

        {network.stations
          .filter((s) => !lineFilter || linesById[lineFilter]?.stationIds.includes(s.id))
          .map((s) => (
            <CircleMarker
              key={s.id}
              center={[s.lat, s.lng]}
              radius={selectedStation === s.id ? 9 : 6}
              pathOptions={{ color: '#1e293b', weight: 2, fillColor: selectedStation === s.id ? '#facc15' : '#fff', fillOpacity: 1 }}
              eventHandlers={{ click: () => { setSelectedBus(null); setParams({ station: s.id }); } }}
            />
          ))}

        {visibleBuses.map((b) => (
          <Marker
            key={b.id}
            position={[b.lat, b.lng]}
            icon={busIcon(b, linesById[b.lineId]?.color ?? '#334155', b.id === selectedBus)}
            zIndexOffset={b.id === selectedBus ? 1000 : 0}
            eventHandlers={{ click: () => { setParams({}); setSelectedBus(b.id); } }}
          />
        ))}

        {me && <CircleMarker center={me} radius={8} pathOptions={{ color: '#fff', weight: 3, fillColor: '#2563eb', fillOpacity: 1 }} />}
      </MapContainer>

      <div className="map-fabs">
        <button className="fab" onClick={locate} aria-label="Vendndodhja ime" title="Vendndodhja ime">
          ◎
        </button>
      </div>

      <div className="map-legend" aria-label="Legjenda">
        <span><i className="lg lg-ok" />Në kohë</span>
        <span><i className="lg lg-warn" />Vonesë</span>
        <span><i className="lg lg-bad" />Bllokadë</span>
        <span className="muted">{visibleBuses.length} autobusë</span>
      </div>

      <Sheet
        open={!!bus}
        onClose={() => setSelectedBus(null)}
        title={bus && (<span className="row gap-s"><LineChip number={bus.lineNumber} color={linesById[bus.lineId]?.color ?? '#333'} size="lg" /> Linja {bus.lineNumber}</span>)}
      >
        {bus && <BusDetails bus={bus} />}
      </Sheet>

      <Sheet open={!!station} onClose={() => setParams({})} title={station && <span>🚏 {station.name}</span>}>
        {station && <ArrivalsList stationId={station.id} max={6} />}
      </Sheet>
    </div>
  );
}
