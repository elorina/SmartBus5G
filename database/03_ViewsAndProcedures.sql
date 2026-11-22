/* =====================================================================
   SmartBus 5G Prishtina - SKRIPTI 3/4: View-t dhe procedurat
   Për analizën e rezultateve 4G vs 5G dhe shfaqjen e linjave.
   ===================================================================== */
USE SmartBusDB;
GO

/* Linjat me stacionet e tyre në rend */
CREATE OR ALTER VIEW dbo.vw_LineStops AS
SELECT l.Id AS LineId, l.Number AS LineNumber, l.FromName, l.ToName, l.Color,
       ls.Seq, s.Id AS StationId, s.Name AS StationName, s.Lat, s.Lng
FROM dbo.Lines l
JOIN dbo.LineStations ls ON ls.LineId = l.Id
JOIN dbo.Stations s      ON s.Id = ls.StationId;
GO

/* Përmbledhje për çdo sesion testimi */
CREATE OR ALTER VIEW dbo.vw_PerfSessionSummary AS
SELECT  s.Id AS SessionId, s.Tag, s.EmulatedMode, s.DetectedEffectiveType, s.StationId,
        s.StartedAt, s.EndedAt, s.DurationMinutes, s.IntervalSeconds,
        COUNT(p.Id)                                              AS Samples,
        SUM(CASE WHEN p.Success = 0 THEN 1 ELSE 0 END)           AS Failed,
        CAST(100.0 * SUM(CASE WHEN p.Success = 0 THEN 1 ELSE 0 END) / NULLIF(COUNT(p.Id), 0) AS DECIMAL(6,2)) AS ErrorRatePct,
        CAST(AVG(CASE WHEN p.Success = 1 THEN p.ClientLatencyMs    END) AS DECIMAL(10,2)) AS AvgClientLatencyMs,
        CAST(AVG(CASE WHEN p.Success = 1 THEN p.ServerProcessingMs END) AS DECIMAL(10,3)) AS AvgServerMs,
        CAST(AVG(CASE WHEN p.Success = 1 THEN p.NetworkLatencyMs   END) AS DECIMAL(10,2)) AS AvgNetworkLatencyMs,
        CAST(MIN(CASE WHEN p.Success = 1 THEN p.NetworkLatencyMs   END) AS DECIMAL(10,2)) AS MinNetworkLatencyMs,
        CAST(MAX(CASE WHEN p.Success = 1 THEN p.NetworkLatencyMs   END) AS DECIMAL(10,2)) AS MaxNetworkLatencyMs,
        CAST(VARP(CASE WHEN p.Success = 1 THEN p.NetworkLatencyMs  END) AS DECIMAL(18,2)) AS VarianceNetworkLatencyMs2,
        CAST(AVG(CASE WHEN p.Success = 1 THEN p.RenderMs           END) AS DECIMAL(10,2)) AS AvgRenderMs,
        CAST(AVG(CASE WHEN p.Success = 1 THEN CAST(p.ResponseBytes AS FLOAT) END) AS DECIMAL(12,1)) AS AvgResponseBytes
FROM dbo.PerfSessions s
LEFT JOIN dbo.PerfSamples p ON p.SessionId = s.Id
GROUP BY s.Id, s.Tag, s.EmulatedMode, s.DetectedEffectiveType, s.StationId,
         s.StartedAt, s.EndedAt, s.DurationMinutes, s.IntervalSeconds;
GO

/* Krahasimi 4G vs 5G: mesatare, mediane, P95, devijim standard */
CREATE OR ALTER PROCEDURE dbo.usp_PerfComparison
AS
BEGIN
    SET NOCOUNT ON;
    ;WITH ok AS (
        SELECT s.Tag, p.NetworkLatencyMs, p.ClientLatencyMs, p.ServerProcessingMs, p.ResponseBytes,
               PERCENTILE_CONT(0.5)  WITHIN GROUP (ORDER BY p.NetworkLatencyMs) OVER (PARTITION BY s.Tag) AS Median,
               PERCENTILE_CONT(0.95) WITHIN GROUP (ORDER BY p.NetworkLatencyMs) OVER (PARTITION BY s.Tag) AS P95
        FROM dbo.PerfSamples p
        JOIN dbo.PerfSessions s ON s.Id = p.SessionId
        WHERE p.Success = 1
    )
    SELECT  Tag,
            COUNT(*)                                  AS Samples,
            CAST(AVG(NetworkLatencyMs) AS DECIMAL(10,2)) AS AvgNetworkLatencyMs,
            CAST(MAX(Median) AS DECIMAL(10,2))        AS MedianNetworkLatencyMs,
            CAST(MAX(P95)    AS DECIMAL(10,2))        AS P95NetworkLatencyMs,
            CAST(STDEVP(NetworkLatencyMs) AS DECIMAL(10,2)) AS StdDevMs,
            CAST(VARP(NetworkLatencyMs)   AS DECIMAL(18,2)) AS VarianceMs2,
            CAST(AVG(ClientLatencyMs) AS DECIMAL(10,2))     AS AvgClientLatencyMs,
            CAST(AVG(ServerProcessingMs) AS DECIMAL(10,3))  AS AvgServerMs,
            CAST(SUM(CAST(ResponseBytes AS FLOAT)) * 8 / NULLIF(SUM(ClientLatencyMs) / 1000.0, 0) / 1000.0 AS DECIMAL(12,1)) AS ThroughputKbps
    FROM ok
    GROUP BY Tag
    ORDER BY Tag;
END
GO

/* Fshin sesionet e vjetra (mbahen vetëm @KeepDays ditët e fundit) */
CREATE OR ALTER PROCEDURE dbo.usp_PurgeOldPerfSessions @KeepDays INT = 90
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM dbo.PerfSessions WHERE EndedAt < DATEADD(DAY, -@KeepDays, SYSDATETIMEOFFSET());
    SELECT @@ROWCOUNT AS SesioneTeFshira;
END
GO

PRINT N'View-t dhe procedurat u krijuan.';
GO
