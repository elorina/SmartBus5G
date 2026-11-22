/* =====================================================================
   SmartBus 5G Prishtina - SKRIPTI 4/4: Pyetje shembull (për punimin / demonstrim)
   ===================================================================== */
USE SmartBusDB;
GO

-- 1) Të gjitha linjat
SELECT * FROM dbo.Lines ORDER BY CAST(Number AS INT);

-- 2) Stacionet e linjës 4 (Mati 1 -> Gërmia) sipas rendit
SELECT Seq, StationName, Lat, Lng FROM dbo.vw_LineStops WHERE LineId = N'L4' ORDER BY Seq;

-- 3) Stacionet që shërbehen nga më shumë se një linjë (nyje transferimi)
SELECT s.Id, s.Name, COUNT(*) AS Linja
FROM dbo.LineStations ls JOIN dbo.Stations s ON s.Id = ls.StationId
GROUP BY s.Id, s.Name HAVING COUNT(*) > 1
ORDER BY Linja DESC, s.Name;

-- 4) Përmbledhja e çdo sesioni të testimit
SELECT * FROM dbo.vw_PerfSessionSummary ORDER BY StartedAt DESC;

-- 5) Krahasimi 4G vs 5G (mesatare, mediane, P95, devijim, throughput)
EXEC dbo.usp_PerfComparison;

-- 6) Matjet e fundit
SELECT TOP (50) s.Tag, p.Seq, p.[Timestamp], p.ClientLatencyMs, p.ServerProcessingMs, p.NetworkLatencyMs, p.Success
FROM dbo.PerfSamples p JOIN dbo.PerfSessions s ON s.Id = p.SessionId
ORDER BY p.[Timestamp] DESC;
GO
