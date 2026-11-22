# Përmbledhje e projektit SmartBus 5G Prishtina (për bisedë të re)

## Konteksti
- Projekti bazohet në punimin: `C:\Users\Elorina\Downloads\Zhvillimi i një aplikacioni për rrjetat 5G për të ndihmuar udhtarët e autobusëve në Prishtinë (1).docx` (autore: Vesa Ademi, Natyra Arifi – UBT).
- Kërkesa: aplikacion me **backend .NET** dhe **frontend React**, i optimizuar për **mobile**.
- Vendndodhja e kodit: `C:\Users\Elorina\SmartBus5G`
- Mjetet në PC: .NET SDK 10.0.102, Node 24, npm 11. Git NUK është i instaluar.

## Çfarë është ndërtuar (gjithçka funksionon, e testuar me HTTP)

### Backend – `backend/SmartBus.Api` (.NET 10, Minimal API, EF Core 10.0.15 + SQLite)
- `Data/PrishtinaNetwork.cs` – 24 stacione dhe 6 linja demonstruese (linja 4 Mati 1 → Gërmia çdo 5 min; të tjerat 10–30 min). Orari 06:00–00:00.
- `Services/BusSimulator.cs` – simulon OBU-të (GPS + APC + Teltonika): 18 autobusë, trafik, orë piku, bllokada, ndalesa, pasagjerë. Dërgon telemetri çdo 1 s.
- `Services/TelemetryBus.cs` – broker në memorie (abstraksion për MQTT/Kafka).
- `Services/EdgeProcessor.cs` – shtresa Edge/MEC: projekton GPS në rrugë, llogarit vonesën ndaj orarit, statusin (<1 min në kohë, 1–5 min vonesë, >5 min bllokadë, me histerezë), stacionin e radhës, ETA, njoftime kur ndryshon statusi.
- `Services/EtaService.cs` – mbërritjet për stacion (Haversine + shpejtësia mesatare) + `ScheduleService`.
- `Services/AnalyticsService.cs` – KPI për operatorin + trendi (pikë çdo 30 s, 2 orë).
- `Services/NetworkEmulation.cs` – header `X-Network-Mode: 4G|5G` shton vonesë të emuluar (5G ≈12 ms, 4G ≈55 ms + luhatje).
- `Services/PerfStats.cs` – latenca, mediana, P95, dev. standard, jitter, throughput.
- `Data/AppDbContext.cs` – tabelat PerfSession / PerfSample (SQLite `smartbus.db`).
- `Endpoints/TransitEndpoints.cs` – /api/health, /network, /lines, /lines/{id}/schedule, /stations, /stations/{id}/arrivals, /buses, /alerts, **/stream/buses (SSE, 2.5 s 5G / 5 s 4G)**, /analytics/summary, /analytics/trend, POST /telemetry (X-Api-Key), POST /sim/incident, /sim/clear.
- `Endpoints/PerfEndpoints.cs` – /api/perf/probe (Server-Timing), sessions CRUD, /compare, export CSV/JSON.
- Porta: http://localhost:5080. Shërben edhe frontend-in e ndërtuar nga `wwwroot`.

### Frontend – `frontend` (React 19, TypeScript 7, Vite 8, Leaflet/OSM, Recharts)
- Mobile-first: shirit lart me statusin e lidhjes, navigim poshtë me 5 tab-e, bottom sheets, dark mode, PWA (manifest + ikonë).
- Faqet: **Harta**, **Stacionet** (+ detaji i stacionit), **Orari**, **Operatori**, **Testi 5G**.
- `hooks/useLiveBuses.ts` – SSE me fallback në polling (riprovë SSE çdo 30 s).
- `hooks/useNetworkInfo.ts` – navigator.connection.
- `context/AppContext.tsx` – gjendja globale, të preferuarat, njoftimet (Notification API), "më njofto 3 min para".
- Faqet Operatori dhe Testi 5G ngarkohen me lazy loading.

### Dokumentim
- `README.md` – kërkesat funksionale/jo-funksionale (të lidhura me kapitujt e punimit), arkitektura, si të niset, API, konfigurimi, kufizimet.
- `.gitignore`

## Si niset
```powershell
# Një server (frontend i ndërtuar brenda backend-it)
cd C:\Users\Elorina\SmartBus5G\backend\SmartBus.Api
dotnet run            # → http://localhost:5080

# Zhvillim (ndryshimet shfaqen menjëherë) – terminal i dytë
cd C:\Users\Elorina\SmartBus5G\frontend
npm run dev           # → http://localhost:5173 (edhe nga telefoni: http://<IP-e-PC>:5173)

# Pas ndryshimeve në frontend, për versionin në 5080:
npm run build:backend
```

## Kufizime / hapat e mundshëm të ardhshëm
- Ndërfaqja NUK është kontrolluar vizualisht në shfletues nga Claude (Chrome extension s'ishte i lidhur) – duhet parë dhe rregulluar pamja nëse duhet.
- Linjat/koordinatat janë demonstruese; rrugët janë vija të drejta mes stacioneve (mund të shtohen pika të ndërmjetme ose GTFS real).
- Pa autentifikim për panelin e operatorit dhe /sim/* (shto JWT/role).
- Ndrysho `Telemetry:ApiKey` në `appsettings.json` para publikimit.
- Për HTTPS (gjeolokacion + njoftime në telefon) → publikim, p.sh. Azure App Service.
- Ide: broker real MQTT/Kafka, PostgreSQL, Web Push me Service Worker, histogramë në testin e performancës, aplikacion native.
