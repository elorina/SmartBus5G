# Baza e të dhënave – SQL Server (SSMS 20)

Baza: **SmartBusDB** · Serveri: `localhost` (instanca e paracaktuar `MSSQLSERVER`) · Autentikim: Windows.

## Si krijohet në SSMS
1. Hape **SSMS 20** → Connect: Server name `localhost`, Authentication `Windows Authentication`
   (nëse del gabim certifikate: Options → Connection Properties → shëno *Trust server certificate*).
2. File → Open → File… dhe ekzekuto me **F5** sipas rendit:

| # | Skedari | Çfarë bën |
|---|---------|-----------|
| 1 | `01_CreateDatabase.sql` | Krijon bazën `SmartBusDB` dhe tabelat |
| 2 | `02_SeedData.sql` | 24 stacione, 6 linja, 42 lidhje linjë–stacion |
| 3 | `03_ViewsAndProcedures.sql` | `vw_LineStops`, `vw_PerfSessionSummary`, `usp_PerfComparison`, `usp_PurgeOldPerfSessions` |
| 4 | `04_SampleQueries.sql` | Pyetje shembull për demonstrim (opsionale) |
| 5 | `05_RadioNetwork.sql` | Tabela `GnbSites` me 8 stacione bazë 5G të propozuara (për modulin “Rrjeti 5G”) |

Skriptet janë idempotente: mund të ekzekutohen sërish pa humbur matjet e performancës.

## Tabelat
- `Stations`, `Lines`, `LineStations` – rrjeti (të dhëna referuese).
- `PerfSessions`, `PerfSamples` – rezultatet e testit 4G/5G; i shkruan backend-i (EF Core).

## Lidhja me backend-in
`backend/SmartBus.Api/appsettings.json`:
```json
"ConnectionStrings": {
  "Default": "Server=localhost;Database=SmartBusDB;Integrated Security=True;TrustServerCertificate=True;Encrypt=False;MultipleActiveResultSets=True"
}
```
Për SQL Authentication: `Server=localhost;Database=SmartBusDB;User Id=sa;Password=...;TrustServerCertificate=True`.
Për instancë me emër: `Server=localhost\\SQLEXPRESS;...`.

Opsionale: `"Database": { "AutoCreate": true }` e krijon vetëm tabelat e performancës me EF (pa skriptet).

## Eksport
Nga SSMS: Tasks → Export Data, ose nga aplikacioni: `/api/perf/sessions/{id}/export?format=csv` (ose `json`).
