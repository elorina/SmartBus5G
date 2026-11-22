namespace SmartBus.Api.Services;

/// <summary>Profil i emulimit të rrjetit radio (RTT bazë, luhatje, shpërthime vonese).</summary>
public sealed record NetworkProfile(string Name, double BaseMs, double JitterSdMs, double SpikeProbability, double SpikeMinMs, double SpikeMaxMs, int StreamIntervalMs)
{
    // Vlerat janë të përafërta me matjet tipike në terren: 5G SA ~10–20 ms, 4G LTE ~40–80 ms me luhatje më të mëdha.
    public static readonly NetworkProfile FiveG = new("5G", 12, 4, 0.005, 40, 120, 2500);
    public static readonly NetworkProfile FourG = new("4G", 55, 20, 0.06, 150, 600, 5000);

    public static NetworkProfile? Resolve(HttpContext ctx)
    {
        var raw = ctx.Request.Headers["X-Network-Mode"].FirstOrDefault() ?? ctx.Request.Query["net"].FirstOrDefault();
        return raw?.Trim().ToUpperInvariant() switch
        {
            "5G" => FiveG,
            "4G" => FourG,
            _ => null
        };
    }

    public double SampleDelayMs(Random rng)
    {
        // Box–Muller për shpërndarje normale
        var u1 = 1.0 - rng.NextDouble();
        var u2 = rng.NextDouble();
        var z = Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
        var d = Math.Max(1, BaseMs + z * JitterSdMs);
        if (rng.NextDouble() < SpikeProbability) d += SpikeMinMs + rng.NextDouble() * (SpikeMaxMs - SpikeMinMs);
        return d;
    }
}

/// <summary>
/// Emulon vonesën e rrjetit 4G/5G për kërkesat API kur klienti dërgon <c>X-Network-Mode</c> (ose <c>?net=</c>).
/// Pa këtë header, kërkesat kalojnë pa vonesë shtesë – matja është atëherë e rrjetit real të pajisjes.
/// </summary>
public sealed class NetworkEmulationMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        var path = ctx.Request.Path;
        var profile = path.StartsWithSegments("/api") && !path.StartsWithSegments("/api/stream")
            ? NetworkProfile.Resolve(ctx)
            : null;

        if (profile is not null)
        {
            var delay = profile.SampleDelayMs(Random.Shared);
            ctx.Response.Headers["X-Emulated-Network"] = profile.Name;
            ctx.Response.Headers["X-Emulated-Delay-Ms"] = Math.Round(delay).ToString();
            await Task.Delay(TimeSpan.FromMilliseconds(delay), ctx.RequestAborted);
        }

        await next(ctx);
    }
}
