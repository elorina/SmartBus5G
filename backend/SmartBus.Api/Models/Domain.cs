using System.Text.Json.Serialization;

namespace SmartBus.Api.Models;

/// <summary>Stacion autobusi (pikë referimi në hartë).</summary>
public sealed record Station(string Id, string Name, double Lat, double Lng);

/// <summary>
/// Linjë autobusi. <see cref="StationIds"/> janë të renditura në drejtimin 0 (Nga → Deri).
/// Drejtimi 1 është rruga e kundërt.
/// </summary>
public sealed record BusLine(
    string Id,
    string Number,
    string From,
    string To,
    string Color,
    int FrequencyMinutes,
    double PlannedSpeedKmh,
    int Capacity,
    IReadOnlyList<string> StationIds);

[JsonConverter(typeof(JsonStringEnumConverter<BusStatus>))]
public enum BusStatus
{
    [JsonStringEnumMemberName("on-time")] OnTime,
    [JsonStringEnumMemberName("delayed")] Delayed,
    [JsonStringEnumMemberName("traffic-jam")] TrafficJam
}

/// <summary>
/// Mesazhi që dërgon OBU (Teltonika TRB500) përmes 5G drejt Edge/MEC.
/// I njëjti format përdoret nga simulatori dhe nga endpoint-i POST /api/telemetry.
/// </summary>
public sealed class TelemetryMessage
{
    public required string BusId { get; init; }
    public required string LineId { get; init; }
    /// <summary>0 = Nga → Deri, 1 = kthim.</summary>
    public int Direction { get; init; }
    /// <summary>Koha e nisjes së planifikuar të udhëtimit aktual (UTC).</summary>
    public DateTimeOffset TripStart { get; init; }
    public double Lat { get; init; }
    public double Lng { get; init; }
    /// <summary>Shpejtësia nga CAN-bus / GNSS (km/h).</summary>
    public double SpeedKmh { get; init; }
    public double Heading { get; init; }
    /// <summary>APC (Hella Aglaia): pasagjerë në bord.</summary>
    public int PassengersOnBoard { get; init; }
    public int Boarded { get; init; }
    public int Alighted { get; init; }
    public DateTimeOffset Timestamp { get; init; }
    /// <summary>Vendoset vetëm nga simulatori; nuk lexohet nga JSON i jashtëm.</summary>
    [JsonIgnore] public bool Simulated { get; init; }
}

/// <summary>Gjendja e përpunuar e autobusit (rezultat i Edge/MEC).</summary>
public sealed class BusSnapshot
{
    public required string Id { get; init; }
    public required string LineId { get; init; }
    public required string LineNumber { get; init; }
    public int Direction { get; init; }
    public required string Destination { get; init; }
    public double Lat { get; init; }
    public double Lng { get; init; }
    public double SpeedKmh { get; init; }
    public double AvgSpeedKmh { get; init; }
    public double Heading { get; init; }
    public int Passengers { get; init; }
    public int Capacity { get; init; }
    public double OccupancyPct { get; init; }
    public double DelaySeconds { get; init; }
    public BusStatus Status { get; init; }
    public string? NextStationId { get; init; }
    public string? NextStationName { get; init; }
    public double? NextStationEtaSeconds { get; init; }
    public double ProgressPct { get; init; }
    public DateTimeOffset LastUpdated { get; init; }
    public bool Simulated { get; init; }
}

public sealed record Arrival(
    string BusId,
    string LineId,
    string LineNumber,
    string LineColor,
    string Destination,
    double EtaSeconds,
    DateTimeOffset ScheduledArrival,
    DateTimeOffset EstimatedArrival,
    double DelaySeconds,
    BusStatus Status,
    double OccupancyPct,
    double DistanceMeters);

public sealed record BusAlert(
    long Id,
    string BusId,
    string LineId,
    string LineNumber,
    BusStatus From,
    BusStatus To,
    double DelaySeconds,
    string Message,
    DateTimeOffset Timestamp);
