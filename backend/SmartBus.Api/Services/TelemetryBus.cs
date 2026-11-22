using System.Threading.Channels;
using SmartBus.Api.Models;

namespace SmartBus.Api.Services;

/// <summary>
/// Broker mesazhesh në proces (abstraksion i MQTT / Kafka nga arkitektura).
/// OBU-të (simulatori ose endpoint-i HTTP) publikojnë; procesori Edge konsumon.
/// Për prodhim mund të zëvendësohet me MQTTnet ose Confluent.Kafka pa ndryshuar konsumatorin.
/// </summary>
public interface ITelemetryBus
{
    ValueTask PublishAsync(TelemetryMessage message, CancellationToken ct = default);
    IAsyncEnumerable<TelemetryMessage> ReadAllAsync(CancellationToken ct);
}

public sealed class InMemoryTelemetryBus : ITelemetryBus
{
    private readonly Channel<TelemetryMessage> _channel = Channel.CreateBounded<TelemetryMessage>(
        new BoundedChannelOptions(10_000) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public ValueTask PublishAsync(TelemetryMessage message, CancellationToken ct = default) =>
        _channel.Writer.WriteAsync(message, ct);

    public IAsyncEnumerable<TelemetryMessage> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}
