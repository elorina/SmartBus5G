import 'leaflet/dist/leaflet.css';
import './styles.css';
import { lazy, StrictMode, Suspense } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter, Route, Routes } from 'react-router-dom';
import { Layout } from './components/Layout';
import { Spinner } from './components/ui';
import { AppProvider } from './context/AppContext';
import { MapPage } from './pages/MapPage';
import { SchedulePage } from './pages/SchedulePage';
import { StationDetailPage, StationsPage } from './pages/StationsPage';

// Faqet me grafikë (recharts) ngarkohen vetëm kur hapen – ngarkim më i shpejtë në telefon.
const OperatorPage = lazy(() => import('./pages/OperatorPage').then((m) => ({ default: m.OperatorPage })));
const PerfPage = lazy(() => import('./pages/PerfPage').then((m) => ({ default: m.PerfPage })));
const RadioPage = lazy(() => import('./pages/RadioPage').then((m) => ({ default: m.RadioPage })));

const fallback = <div className="center-fill"><Spinner /></div>;

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <BrowserRouter>
      <AppProvider>
        <Routes>
          <Route element={<Layout />}>
            <Route index element={<MapPage />} />
            <Route path="stations" element={<StationsPage />} />
            <Route path="stations/:id" element={<StationDetailPage />} />
            <Route path="schedule" element={<SchedulePage />} />
            <Route path="operator" element={<Suspense fallback={fallback}><OperatorPage /></Suspense>} />
            <Route path="perf" element={<Suspense fallback={fallback}><PerfPage /></Suspense>} />
            <Route path="radio" element={<Suspense fallback={fallback}><RadioPage /></Suspense>} />
            <Route path="*" element={<MapPage />} />
          </Route>
        </Routes>
      </AppProvider>
    </BrowserRouter>
  </StrictMode>,
);
