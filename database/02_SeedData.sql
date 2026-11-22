/* =====================================================================
   SmartBus 5G Prishtina - SKRIPTI 2/4: Të dhënat fillestare
   24 stacione, 6 linja dhe renditja e stacioneve (njësoj si PrishtinaNetwork.cs)
   Idempotent: fshin dhe fut përsëri vetëm të dhënat referuese.
   ===================================================================== */
USE SmartBusDB;
GO

SET NOCOUNT ON;
BEGIN TRAN;

DELETE FROM dbo.LineStations;
DELETE FROM dbo.Lines;
DELETE FROM dbo.Stations;

INSERT INTO dbo.Stations (Id, Name, Lat, Lng) VALUES
 (N'S01', N'Stacioni i Autobusëve',   42.645500, 21.140000),
 (N'S02', N'Kalabria (UBT)',          42.644500, 21.147500),
 (N'S03', N'Lakrishte',               42.647000, 21.155500),
 (N'S04', N'QKUK – Spitali',          42.650500, 21.160000),
 (N'S05', N'Dardania',                42.654000, 21.152500),
 (N'S06', N'Ulpiana',                 42.656000, 21.159000),
 (N'S07', N'Universiteti',            42.658000, 21.163000),
 (N'S08', N'Sheshi Nëna Terezë',      42.660500, 21.162500),
 (N'S09', N'Sheshi Skënderbeu',       42.663500, 21.164000),
 (N'S10', N'Pallati i Rinisë',        42.658500, 21.157500),
 (N'S11', N'Arbëria',                 42.665000, 21.150500),
 (N'S12', N'Tophane',                 42.668000, 21.166500),
 (N'S13', N'Kodra e Trimave',         42.670000, 21.172000),
 (N'S14', N'Kodra e Diellit',         42.664000, 21.179000),
 (N'S15', N'Bregu i Diellit',         42.657500, 21.173000),
 (N'S16', N'Mati 1',                  42.653000, 21.181000),
 (N'S17', N'Rruga B',                 42.660000, 21.188000),
 (N'S18', N'Gërmia',                  42.670500, 21.197000),
 (N'S19', N'Veternik',                42.637500, 21.150000),
 (N'S20', N'Emshir',                  42.632000, 21.160000),
 (N'S21', N'Hajvali',                 42.619000, 21.179000),
 (N'S22', N'Bulevardi Bill Clinton',  42.652000, 21.146000),
 (N'S23', N'Qafa',                    42.662000, 21.169000),
 (N'S24', N'Stadiumi Fadil Vokrri',   42.663000, 21.156000);

INSERT INTO dbo.Lines (Id, Number, FromName, ToName, Color, FrequencyMinutes, PlannedSpeedKmh, Capacity) VALUES
 (N'L1', N'1', N'Stacioni i Autobusëve', N'Kodra e Diellit',  '#2563eb', 10, 18,  80),
 (N'L2', N'2', N'Veternik',              N'Tophane',          '#16a34a', 15, 18,  80),
 (N'L3', N'3', N'Emshir',                N'Arbëria',          '#9333ea', 12, 18,  80),
 (N'L4', N'4', N'Mati 1',                N'Gërmia',           '#e11d48',  5, 18, 100),
 (N'L5', N'5', N'Hajvali',               N'Sheshi Skënderbeu','#ea580c', 20, 20,  80),
 (N'L6', N'6', N'Kalabria (UBT)',        N'Rruga B',          '#0891b2', 30, 18,  80);

INSERT INTO dbo.LineStations (LineId, Seq, StationId) VALUES
 (N'L1',1,N'S01'),(N'L1',2,N'S22'),(N'L1',3,N'S05'),(N'L1',4,N'S10'),(N'L1',5,N'S08'),(N'L1',6,N'S23'),(N'L1',7,N'S15'),(N'L1',8,N'S14'),
 (N'L2',1,N'S19'),(N'L2',2,N'S03'),(N'L2',3,N'S04'),(N'L2',4,N'S06'),(N'L2',5,N'S07'),(N'L2',6,N'S08'),(N'L2',7,N'S09'),(N'L2',8,N'S12'),
 (N'L3',1,N'S20'),(N'L3',2,N'S03'),(N'L3',3,N'S05'),(N'L3',4,N'S24'),(N'L3',5,N'S11'),
 (N'L4',1,N'S16'),(N'L4',2,N'S15'),(N'L4',3,N'S23'),(N'L4',4,N'S09'),(N'L4',5,N'S12'),(N'L4',6,N'S13'),(N'L4',7,N'S18'),
 (N'L5',1,N'S21'),(N'L5',2,N'S16'),(N'L5',3,N'S15'),(N'L5',4,N'S07'),(N'L5',5,N'S08'),(N'L5',6,N'S09'),
 (N'L6',1,N'S02'),(N'L6',2,N'S22'),(N'L6',3,N'S03'),(N'L6',4,N'S04'),(N'L6',5,N'S06'),(N'L6',6,N'S15'),(N'L6',7,N'S16'),(N'L6',8,N'S17');

COMMIT;

SELECT (SELECT COUNT(*) FROM dbo.Stations)     AS Stacione,
       (SELECT COUNT(*) FROM dbo.Lines)        AS Linja,
       (SELECT COUNT(*) FROM dbo.LineStations) AS StacioneNeLinja;
GO
