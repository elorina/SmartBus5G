# SmartBus 5G Prishtina

Aplikacion demonstrues për punimin **"Zhvillimi i një aplikacioni për rrjetat 5G për të ndihmuar udhëtarët e autobusëve në Prishtinë"**.

- **Backend:** ASP.NET Core (.NET 10), Minimal API, EF Core + SQL Server (SSMS), Server-Sent Events
- **Frontend:** React 19 + TypeScript + Vite, Leaflet/OpenStreetMap, Recharts, i dizajnuar **mobile-first** (PWA, mund të instalohet në telefon)

---

## 1. Kërkesat e aplikacionit (nga punimi)

### Kërkesat funksionale

| # | Kërkesa | Burimi në punim | Ku realizohet |
|---|---------|-----------------|---------------|
| F1 | Lokalizimi i autobusëve në kohë reale në hartë | V.A, VI.B.1 | `MapPage`, `/api/stream/buses` |
| F2 | Parashikimi i kohës së mbërritjes (ETA) nga distanca + shpejtësia mesatare | VI.B.2 | `EtaService.cs`, `/api/stations/{id}/arrivals` |
| F3 | Hartë interaktive (zoom, lëvizje, zgjedhje e autobusit/stacionit) | VI.B.3 | `MapPage` (Leaflet) |
| F4 | Stacionet në hartë, zgjedhja e stacionit dhe autobusët që kalojnë aty | VI.B.4 | `StationsPage`, `StationDetailPage` |
| F5 | Statusi automatik: < 1 min **në kohë**, 1–5 min **me vonesë**, > 5 min **bllokadë trafiku** | V.D, VI.B.5 | `StatusRules` në `EdgeProcessor.cs` |
| F6 | Numërimi i pasagjerëve (APC) dhe niveli i mbushjes | V.B | telemetria `passengersOnBoard/boarded`, `OccupancyBar` |
| F7 | Përmbledhje analitike për operatorët (aktivë, vonesa mesatare, shpërndarja e statusit) | VI.B.6 | `OperatorPage`, `/api/analytics/*` |
| F8 | Orari 06:00–00:00 për çdo linjë me frekuencë (linja 4 Mat → Gërmi çdo 5 min, të tjerat 10–30 min) | VI.B.7 | `SchedulePage`, `ScheduleService` |
| F9 | Përditësime çdo 2.5 s me SSE; **Polling** automatik si rezervë | V.D | `useLiveBuses.ts` |
| F10 | Testi i performancës 4G vs 5G: kohëzgjatja, intervali, stacioni; latenca e klientit, koha e serverit, renderimi, madhësia, gabimet; latenca e rrjetit, throughput, jitter, P95 | VI.C | `PerfPage`, `/api/perf/*` |
| F11 | Sesionet e etiketuara 4G/5G dhe eksport CSV/JSON | VI.C | `/api/perf/sessions/{id}/export` |
| F12 | Detektimi i rrjetit me `navigator.connection` | VII | `useNetworkInfo.ts` |
| F13 | Njoftime për vonesa + "më njofto kur autobusi është 3 min larg" | VIII (punë e ardhshme) | `AppContext.tsx` |
| F14 | Hyrja e telemetrisë nga OBU reale (Teltonika TRB500) | III.A.2 | `POST /api/telemetry` |

### Kërkesat jo-funksionale

- **Vonesë e ulët:** SSE (push) në vend të kërkesave të përsëritura; procesimi "Edge" në memorie.
- **Besueshmëri:** rikthim automatik i SSE, fallback në polling, riprovë e lidhjes me serverin.
- **Mobile-first:** navigim poshtë, "bottom sheets", butona ≥ 44 px, `safe-area` për iPhone, dark mode, PWA.
- **Shkallëzueshmëri:** broker-i i mesazheve është abstraksion (`ITelemetryBus`) – zëvendësohet me MQTT/Kafka pa ndryshuar logjikën.
- **Siguria:** endpoint-i i telemetrisë kërkon `X-Api-Key`; validim i koordinatave dhe linjave.

### Arkitektura (pasqyrim i Fig. 1–3 të punimit)

```
 Shtresa e terrenit          Edge / MEC                         Cloud
 ┌──────────────────┐   ┌──────────────────────┐   ┌──────────────────────────────┐
 │ BusSimulator     │──▶│ ITelemetryBus        │──▶│ FleetState / Analytics       │
 │ (GNSS+APC+OBU)   │   │ (MQTT/Kafka abstr.)  │   │ REST API + SSE               │──▶ React (telefon/web)
 │ POST /telemetry  │──▶│ EdgeProcessor:       │   │ SQL Server (sesionet e testeve)  │
 │ (OBU reale)      │   │ projeksion, vonesa,  │   └──────────────────────────────┘
 └──────────────────┘   │ status, ETA, APC     │
                        └──────────────────────┘
```

---

## 2. Si ta nisësh

Kërkesat: **.NET SDK 10**, **Node.js 20+**.

### Zhvillim (dy terminale)

```powershell
# Terminali 1 – backend (http://localhost:5080)
cd SmartBus5G\backend\SmartBus.Api
dotnet run

# Terminali 2 – frontend (http://localhost:5173)
cd SmartBus5G\frontend
npm install
npm run dev
```

Hape **http://localhost:5173**. Simulatori nis automatikisht 18 autobusë në 6 linja.

### Në telefon (i njëjti Wi-Fi)

1. Gjeje IP-në e kompjuterit: `ipconfig` → p.sh. `192.168.1.20`.
2. Në telefon hape `http://192.168.1.20:5173` (lejo portin 5173 në Windows Firewall nëse kërkohet).
3. Për testin real 4G/5G: fike Wi-Fi-n në telefon – atëherë duhet që serveri të jetë i arritshëm nga interneti (shih *Publikimi*).
4. "Shto në Home Screen" e instalon si aplikacion (PWA).

> Shënim: gjeolokacioni ("Afër meje") dhe njoftimet në telefon kërkojnë **HTTPS**; me `http://IP` funksionojnë vetëm në `localhost`.

### Prodhim – një server i vetëm

```powershell
cd SmartBus5G\frontend
npm run build:backend          # ndërton React në backend/SmartBus.Api/wwwroot
cd ..\backend\SmartBus.Api
dotnet publish -c Release -o publish
# publish\SmartBus.Api.exe  ose  dotnet publish\SmartBus.Api.dll
```

Pastaj gjithçka hapet në **http://localhost:5080**. (Nëse backend-i ishte nisur para se të krijohej `wwwroot`, rinise.)

Publikimi mund të bëhet në **Azure App Service** (siç përmendet në punim). SSE funksionon në HTTP/1.1 dhe HTTP/2 pa konfigurim shtesë; Azure jep edhe HTTPS, që duhet për gjeolokacionin dhe njoftimet në telefon.

---

## 3. Përdorimi

| Tab | Çfarë bën |
|-----|-----------|
| **Harta** | Autobusët live (ngjyra e kornizës = statusi), filtër linjash, prek autobusin → detaje (shpejtësia, vonesa, pasagjerët, ETA e stacionit të radhës); prek stacionin → mbërritjet |
| **Stacionet** | Kërkim, "Afër meje", të preferuarat ★, mbërritjet me ETA, 🔕/🔔 njoftim 3 min para |
| **Orari** | Nisjet 06:00–00:00 sipas orës, nisja e radhës e theksuar, stacionet e linjës, ★ linjë e preferuar (njoftime për vonesa) |
| **Operatori** | KPI, shpërndarja e statusit, trendi 2 orë, tabela sipas linjave, **"Shkakto bllokadë"** për demonstrim |
| **Testi 5G** | Konfiguro kohëzgjatjen/intervalin/stacionin, etiketo 4G ose 5G, fillo; rezultatet live, krahasimi dhe eksporti CSV/JSON |

Butoni në krye (pika jeshile = SSE live, e verdhë = polling) hap cilësimet: **Real / 5G / 4G** emulim.

### Emulimi 4G/5G – shpjegim i ndershëm

- **Rrjet real:** asnjë vonesë shtesë; matet rrjeti i vërtetë i pajisjes. Kjo është metoda e punimit (telefoni lidhet realisht me 4G ose 5G dhe sesioni etiketohet).
- **Emulim në server:** serveri shton vonesë tipike (5G ≈ 12 ± 4 ms, 4G ≈ 55 ± 20 ms me shpërthime të rastësishme) që demonstrimi të funksionojë edhe në Wi-Fi. Rezultatet e emuluara shënohen "emulim" në listën e sesioneve.
- Formulat: latenca e rrjetit = koha totale në klient − `Server-Timing`; jitter = mesatarja e ndryshimeve absolute mes matjeve të njëpasnjëshme; throughput = bajtët × 8 / koha (kbps).

---

## 4. API

| Metoda | Rruga | Përshkrimi |
|--------|-------|------------|
| GET | `/api/health` | Statusi i shërbimit |
| GET | `/api/network` | Stacionet + linjat me gjeometri |
| GET | `/api/lines/{id}/schedule` | Orari në të dy drejtimet |
| GET | `/api/stations/{id}/arrivals` | Mbërritjet me ETA |
| GET | `/api/buses?lineId=` | Gjendja e flotës |
| GET | `/api/stream/buses?net=5G` | **SSE**: `event: buses` (2.5 s / 5 s) dhe `event: alert` |
| GET | `/api/alerts?after=` | Njoftimet (për polling) |
| GET | `/api/analytics/summary`, `/api/analytics/trend` | Analitika për operatorin |
| POST | `/api/telemetry` | Hyrja nga OBU (header `X-Api-Key`) |
| POST | `/api/sim/incident`, `/api/sim/clear` | Kontroll i simulimit (demo) |
| POST | `/api/admin/network/reload` | Rinis stacionet dhe linjat nga SQL Server pa ristartuar serverin (header `X-Api-Key`) |
| GET | `/api/radio/cells`, `/coverage`, `/network-summary` | Stacionet bazë 5G, harta e mbulimit (RSRP/SINR), përmbledhja sipas linjave |
| GET | `/api/radio/lines/{id}/profile`, `/buses` | Profili i sinjalit përgjatë linjës me handover-e; gjendja live e autobusëve |
| GET | `/api/radio/slices`, `/latency` | Slice-t (SST/5QI), krahasimi i vonesës 4G/5G/MEC |
| POST | `/api/radio/link-budget` | Kalkulator i buxhetit të lidhjes |

> Atribuimi dhe përshkrimi i zgjerimit për lëndën “Rrjetet 5G”: shih `docs/ZGJERIMI_5G.md`.
| GET | `/api/perf/probe?stationId=` | Endpoint-i i matur (kthen `Server-Timing`) |
| POST/GET/DELETE | `/api/perf/sessions[/{id}]` | Sesionet e testit |
| GET | `/api/perf/compare` | Krahasimi 4G vs 5G |
| GET | `/api/perf/sessions/{id}/export?format=csv\|json` | Eksporti |

Header opsional për çdo kërkesë: `X-Network-Mode: 4G | 5G` (emulim).

**Autentikimi i operatorit (JWT):** `POST /api/auth/login` me `{"username","password"}` kthen `token`. Dërgoje si `Authorization: Bearer <token>` te `/api/analytics/*`, `/api/sim/*` dhe `/api/auth/me`. Në zhvillim kredencialet janë në `appsettings.Development.json` (përdorues `operator`); **mos i përdor në prodhim**.

### Shembull: dërgimi i telemetrisë nga OBU reale

```bash
curl -X POST http://localhost:5080/api/telemetry \
  -H "Content-Type: application/json" -H "X-Api-Key: <Telemetry:ApiKey>" \
  -d '[{"busId":"TRB500-01","lineId":"L4","direction":0,"tripStart":"2026-11-21T10:00:00Z",
        "lat":42.6575,"lng":21.173,"speedKmh":28,"heading":300,
        "passengersOnBoard":34,"boarded":3,"alighted":1,"timestamp":"2026-11-21T10:05:00Z"}]'
```

Teltonika TRB500 mund ta dërgojë këtë me HTTP POST (ose përmes Node-RED në serverin Edge).

---

## 5. Konfigurimi (`appsettings.json`)

| Çelësi | Parazgjedhje | Kuptimi |
|--------|--------------|---------|
| `Simulation:Enabled` | `true` | Nis simulatorin e autobusëve |
| `Simulation:RespectServiceHours` | `false` | `true` = autobusët vetëm 06:00–00:00 |
| `Simulation:MaxBusesPerLine` | `6` | |
| `Telemetry:ApiKey` | *(bosh)* | Çelësi për `/api/telemetry` dhe `/api/admin/*`. Pa të, ato kthejnë 401. Vendose me variabël mjedisi `Telemetry__ApiKey` ose `dotnet user-secrets`. Në zhvillim vjen nga `appsettings.Development.json` |
| `Auth:Username` / `Auth:Password` | *(bosh)* | Kredencialet e operatorit. Pa to hyrja çaktivizohet. Në prodhim: `Auth__Username`, `Auth__Password` |
| `Auth:JwtKey` | *(bosh)* | Çelësi i nënshkrimit JWT, të paktën 32 karaktere (`Auth__JwtKey`). Pa të përdoret çelës i përkohshëm |
| `Auth:TokenMinutes` | `480` | Jetëgjatësia e token-it |
| `ConnectionStrings:Default` | `Server=localhost;Database=SmartBusDB;Integrated Security=True;...` | SQL Server – shih `database/README.md` |

---

## 6. Kufizime dhe hapat e ardhshëm

- Linjat dhe koordinatat janë **të përafërta / demonstruese**; rrugët vizatohen si vija të drejta mes stacioneve. Për përdorim real: importo **GTFS** të operatorit dhe gjeometrinë e rrugëve.
- Harta përdor **OpenStreetMap/Leaflet** (pa çelës API) në vend të Google Maps; mund të ndërrohet.
- Broker-i është në memorie; për prodhim: **MQTTnet** ose **Kafka**, DB **PostgreSQL / Azure SQL**.
- Paneli i operatorit dhe kontrollet e simulimit nuk kanë autentifikim – shto JWT/role para publikimit.
- `navigator.connection` nuk mbështetet në iOS dhe nuk raporton kurrë "5g" – prandaj sesionet etiketohen manualisht (siç përshkruhet në kap. VII).
- Njoftimet në sfond (kur aplikacioni është i mbyllur) kërkojnë Service Worker + Web Push.

## Struktura

```
SmartBus5G/
├── backend/SmartBus.Api/
│   ├── Program.cs                 # DI, middleware, endpoint-et
│   ├── Models/Domain.cs           # Station, BusLine, TelemetryMessage, BusSnapshot…
│   ├── Data/PrishtinaNetwork.cs   # stacionet dhe linjat
│   ├── Data/AppDbContext.cs       # EF Core: PerfSession, PerfSample
│   ├── Services/                  # BusSimulator, EdgeProcessor, EtaService, Analytics, NetworkEmulation, PerfStats
│   └── Endpoints/                 # TransitEndpoints, PerfEndpoints
└── frontend/src/
    ├── api/                       # klienti HTTP + tipet
    ├── context/AppContext.tsx     # gjendja globale, njoftimet
    ├── hooks/                     # useLiveBuses (SSE+polling), useNetworkInfo, useArrivals
    ├── components/                # Layout, ArrivalsList, BusDetails, ui
    └── pages/                     # Map, Stations, Schedule, Operator, Perf
```
