/* =====================================================================
   SmartBus 5G Prishtina - SKRIPTI 1/4: Krijimi i bazës dhe tabelave
   Server : SQL Server (SSMS 20)
   Baza   : SmartBusDB
   Ekzekutimi: hape në SSMS dhe shtyp F5. Skripti është idempotent
   (mund të ekzekutohet disa herë pa humbur të dhëna).
   ===================================================================== */

IF DB_ID(N'SmartBusDB') IS NULL
BEGIN
    CREATE DATABASE SmartBusDB;
    PRINT N'Baza SmartBusDB u krijua.';
END
ELSE
    PRINT N'Baza SmartBusDB ekziston tashmë.';
GO

USE SmartBusDB;
GO

/* ---------------------------------------------------------------------
   TË DHËNAT REFERUESE TË RRJETIT (stacione, linja, renditja e stacioneve)
   --------------------------------------------------------------------- */

IF OBJECT_ID(N'dbo.Stations', N'U') IS NULL
CREATE TABLE dbo.Stations
(
    Id   NVARCHAR(16)  NOT NULL CONSTRAINT PK_Stations PRIMARY KEY,
    Name NVARCHAR(100) NOT NULL,
    Lat  DECIMAL(9,6)  NOT NULL,
    Lng  DECIMAL(9,6)  NOT NULL
);
GO

IF OBJECT_ID(N'dbo.Lines', N'U') IS NULL
CREATE TABLE dbo.Lines
(
    Id               NVARCHAR(16)  NOT NULL CONSTRAINT PK_Lines PRIMARY KEY,
    Number           NVARCHAR(8)   NOT NULL CONSTRAINT UQ_Lines_Number UNIQUE,
    FromName         NVARCHAR(100) NOT NULL,
    ToName           NVARCHAR(100) NOT NULL,
    Color            CHAR(7)       NOT NULL,
    FrequencyMinutes INT           NOT NULL CONSTRAINT CK_Lines_Freq CHECK (FrequencyMinutes > 0),
    PlannedSpeedKmh  FLOAT         NOT NULL,
    Capacity         INT           NOT NULL CONSTRAINT CK_Lines_Cap CHECK (Capacity > 0)
);
GO

/* Renditja e stacioneve në çdo linjë (drejtimi 0 = Nga -> Deri) */
IF OBJECT_ID(N'dbo.LineStations', N'U') IS NULL
CREATE TABLE dbo.LineStations
(
    LineId    NVARCHAR(16) NOT NULL,
    Seq       INT          NOT NULL,
    StationId NVARCHAR(16) NOT NULL,
    CONSTRAINT PK_LineStations PRIMARY KEY (LineId, Seq),
    CONSTRAINT FK_LineStations_Lines    FOREIGN KEY (LineId)    REFERENCES dbo.Lines(Id)    ON DELETE CASCADE,
    CONSTRAINT FK_LineStations_Stations FOREIGN KEY (StationId) REFERENCES dbo.Stations(Id)
);
GO

/* ---------------------------------------------------------------------
   TESTI I PERFORMANCËS 4G / 5G (përputhet 1:1 me modelin EF Core)
   --------------------------------------------------------------------- */

IF OBJECT_ID(N'dbo.PerfSessions', N'U') IS NULL
CREATE TABLE dbo.PerfSessions
(
    Id                   UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_PerfSessions PRIMARY KEY,
    Tag                  NVARCHAR(8)      NOT NULL,   -- '4G' ose '5G'
    EmulatedMode         NVARCHAR(16)     NULL,       -- NULL = rrjet real
    DetectedNetworkType  NVARCHAR(32)     NULL,
    DetectedEffectiveType NVARCHAR(32)    NULL,
    DetectedDownlinkMbps FLOAT            NULL,
    DetectedRttMs        FLOAT            NULL,
    StationId            NVARCHAR(16)     NOT NULL,
    DurationMinutes      FLOAT            NOT NULL,
    IntervalSeconds      FLOAT            NOT NULL,
    StartedAt            DATETIMEOFFSET(7) NOT NULL,
    EndedAt              DATETIMEOFFSET(7) NOT NULL,
    UserAgent            NVARCHAR(512)    NULL,
    Note                 NVARCHAR(500)    NULL
);
GO

IF OBJECT_ID(N'dbo.PerfSamples', N'U') IS NULL
CREATE TABLE dbo.PerfSamples
(
    Id                 BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PerfSamples PRIMARY KEY,
    SessionId          UNIQUEIDENTIFIER NOT NULL,
    Seq                INT              NOT NULL,
    [Timestamp]        DATETIMEOFFSET(7) NOT NULL,
    ClientLatencyMs    FLOAT            NOT NULL,
    ServerProcessingMs FLOAT            NOT NULL,
    NetworkLatencyMs   FLOAT            NOT NULL,
    RenderMs           FLOAT            NOT NULL,
    ResponseBytes      INT              NOT NULL,
    Success            BIT              NOT NULL,
    Error              NVARCHAR(300)    NULL,
    CONSTRAINT FK_PerfSamples_PerfSessions FOREIGN KEY (SessionId)
        REFERENCES dbo.PerfSessions(Id) ON DELETE CASCADE
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PerfSessions_Tag' AND object_id = OBJECT_ID(N'dbo.PerfSessions'))
    CREATE INDEX IX_PerfSessions_Tag ON dbo.PerfSessions(Tag);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PerfSamples_SessionId_Seq' AND object_id = OBJECT_ID(N'dbo.PerfSamples'))
    CREATE INDEX IX_PerfSamples_SessionId_Seq ON dbo.PerfSamples(SessionId, Seq);
GO

PRINT N'Tabelat u krijuan: Stations, Lines, LineStations, PerfSessions, PerfSamples.';
GO
