using Microsoft.EntityFrameworkCore;

namespace SmartBus.Api.Data;

/// <summary>Një sesion testimi i performancës (i etiketuar 4G ose 5G).</summary>
public sealed class PerfSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Etiketa e sesionit: "4G" ose "5G".</summary>
    public string Tag { get; set; } = "5G";
    /// <summary>Emulimi i përdorur në server (null = rrjet real).</summary>
    public string? EmulatedMode { get; set; }
    public string? DetectedNetworkType { get; set; }
    public string? DetectedEffectiveType { get; set; }
    public double? DetectedDownlinkMbps { get; set; }
    public double? DetectedRttMs { get; set; }
    public string StationId { get; set; } = "";
    public double DurationMinutes { get; set; }
    public double IntervalSeconds { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset EndedAt { get; set; }
    public string? UserAgent { get; set; }
    public string? Note { get; set; }
    public List<PerfSample> Samples { get; set; } = [];
}

public sealed class PerfSample
{
    public long Id { get; set; }
    public Guid SessionId { get; set; }
    public int Seq { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    /// <summary>Koha totale e kërkesës e matur në klient (ms).</summary>
    public double ClientLatencyMs { get; set; }
    /// <summary>Koha e përpunimit në server (Server-Timing).</summary>
    public double ServerProcessingMs { get; set; }
    /// <summary>Latenca e rrjetit = klient − server.</summary>
    public double NetworkLatencyMs { get; set; }
    public double RenderMs { get; set; }
    public int ResponseBytes { get; set; }
    public bool Success { get; set; }
    public string? Error { get; set; }
}

/// <summary>Rreshti i tabelës dbo.Stations.</summary>
public sealed class StationEntity
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Lat { get; set; }
    public decimal Lng { get; set; }
}

/// <summary>Rreshti i tabelës dbo.Lines.</summary>
public sealed class LineEntity
{
    public string Id { get; set; } = "";
    public string Number { get; set; } = "";
    public string FromName { get; set; } = "";
    public string ToName { get; set; } = "";
    public string Color { get; set; } = "#000000";
    public int FrequencyMinutes { get; set; }
    public double PlannedSpeedKmh { get; set; }
    public int Capacity { get; set; }
}

/// <summary>Rreshti i tabelës dbo.LineStations (renditja e stacioneve në linjë).</summary>
public sealed class LineStationEntity
{
    public string LineId { get; set; } = "";
    public int Seq { get; set; }
    public string StationId { get; set; } = "";
}

/// <summary>Rreshti i tabelës dbo.GnbSites (vendndodhjet e propozuara të stacioneve bazë 5G).</summary>
public sealed class GnbSiteEntity
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Lat { get; set; }
    public decimal Lng { get; set; }
    public double HeightM { get; set; } = 25;
    public double TxPowerDbm { get; set; } = 53;
    public double AntennaGainDbi { get; set; } = 15;
    public double FrequencyGhz { get; set; } = 3.5;
    public double BandwidthMhz { get; set; } = 100;
}

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<GnbSiteEntity> GnbSites => Set<GnbSiteEntity>();
    public DbSet<PerfSession> PerfSessions => Set<PerfSession>();
    public DbSet<PerfSample> PerfSamples => Set<PerfSample>();
    public DbSet<StationEntity> Stations => Set<StationEntity>();
    public DbSet<LineEntity> Lines => Set<LineEntity>();
    public DbSet<LineStationEntity> LineStations => Set<LineStationEntity>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<GnbSiteEntity>(e =>
        {
            e.ToTable("GnbSites"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(16);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Lat).HasPrecision(9, 6);
            e.Property(x => x.Lng).HasPrecision(9, 6);
        });
        b.Entity<StationEntity>(e =>
        {
            e.ToTable("Stations"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(16);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Lat).HasPrecision(9, 6);
            e.Property(x => x.Lng).HasPrecision(9, 6);
        });
        b.Entity<LineEntity>(e =>
        {
            e.ToTable("Lines"); e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(16);
            e.Property(x => x.Number).HasMaxLength(8);
            e.Property(x => x.FromName).HasMaxLength(100);
            e.Property(x => x.ToName).HasMaxLength(100);
            e.Property(x => x.Color).HasColumnType("char(7)");
        });
        b.Entity<LineStationEntity>(e =>
        {
            e.ToTable("LineStations"); e.HasKey(x => new { x.LineId, x.Seq });
            e.Property(x => x.LineId).HasMaxLength(16);
            e.Property(x => x.StationId).HasMaxLength(16);
        });

        b.Entity<PerfSession>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Tag).HasMaxLength(8);
            e.Property(x => x.EmulatedMode).HasMaxLength(16);
            e.Property(x => x.DetectedNetworkType).HasMaxLength(32);
            e.Property(x => x.DetectedEffectiveType).HasMaxLength(32);
            e.Property(x => x.StationId).HasMaxLength(16);
            e.Property(x => x.UserAgent).HasMaxLength(512);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasMany(x => x.Samples).WithOne().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.Tag);
        });
        b.Entity<PerfSample>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Error).HasMaxLength(300);
            e.HasIndex(x => new { x.SessionId, x.Seq });
        });
    }
}
