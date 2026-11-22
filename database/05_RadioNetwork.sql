/* =====================================================================
   SmartBus 5G Prishtina - SKRIPTI 5: Rrjeti radio 5G (vendndodhjet e gNodeB)
   8 vendndodhje të propozuara (planifikim, jo infrastrukturë reale) në bandën n78 (3.5 GHz, 100 MHz).
   Backend-i i përdor për të llogaritur mbulimin (RSRP), SINR, ndërrimin e qelizës (handover)
   dhe kapacitetin e vlerësuar përgjatë çdo linje.
   Idempotent: mund të ekzekutohet disa herë.
   ===================================================================== */
USE SmartBusDB;
GO

IF OBJECT_ID(N'dbo.GnbSites', N'U') IS NULL
CREATE TABLE dbo.GnbSites
(
    Id             NVARCHAR(16)  NOT NULL CONSTRAINT PK_GnbSites PRIMARY KEY,
    Name           NVARCHAR(100) NOT NULL,
    Lat            DECIMAL(9,6)  NOT NULL,
    Lng            DECIMAL(9,6)  NOT NULL,
    HeightM        FLOAT         NOT NULL CONSTRAINT DF_GnbSites_H   DEFAULT (25),    -- lartësia e antenës (m)
    TxPowerDbm     FLOAT         NOT NULL CONSTRAINT DF_GnbSites_P   DEFAULT (53),    -- fuqia totale (dBm), p.sh. 200 W = 53 dBm
    AntennaGainDbi FLOAT         NOT NULL CONSTRAINT DF_GnbSites_G   DEFAULT (15),    -- përfitimi i antenës (dBi)
    FrequencyGhz   FLOAT         NOT NULL CONSTRAINT DF_GnbSites_F   DEFAULT (3.5),   -- banda n78
    BandwidthMhz   FLOAT         NOT NULL CONSTRAINT DF_GnbSites_B   DEFAULT (100)
);
GO

BEGIN TRAN;
DELETE FROM dbo.GnbSites;
INSERT INTO dbo.GnbSites (Id, Name, Lat, Lng) VALUES
 (N'G01', N'gNB Qendra',            42.660000, 21.163000),
 (N'G02', N'gNB Kalabria',          42.645000, 21.148000),
 (N'G03', N'gNB Dardania',          42.654000, 21.152000),
 (N'G04', N'gNB Mati 1',            42.653000, 21.181000),
 (N'G05', N'gNB Gërmia',            42.670000, 21.196000),
 (N'G06', N'gNB Veternik',          42.638000, 21.150000),
 (N'G07', N'gNB Hajvali',           42.619000, 21.179000),
 (N'G08', N'gNB Kodra e Trimave',   42.670000, 21.172000);
COMMIT;

SELECT COUNT(*) AS GnbSites FROM dbo.GnbSites;
GO
