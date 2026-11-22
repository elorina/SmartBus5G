using Microsoft.EntityFrameworkCore;
using SmartBus.Api.Data;
using SmartBus.Api.Endpoints;
using SmartBus.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// --- Cloud layer: DB (SQL Server; skriptet ndodhen te /database) ---
builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")
        ?? "Server=localhost;Database=SmartBusDB;Integrated Security=True;TrustServerCertificate=True;Encrypt=False",
        sql => sql.EnableRetryOnFailure()));

// --- Rrjeti statik + gjendja e flotës ---
builder.Services.AddSingleton<TransitNetwork>();
builder.Services.AddSingleton<FleetState>();
builder.Services.AddSingleton<NetworkReloader>();
builder.Services.AddSingleton<RadioNetwork>();
builder.Services.AddSingleton<ITelemetryBus, InMemoryTelemetryBus>();
builder.Services.AddSingleton<EtaService>();
builder.Services.AddSingleton<ScheduleService>();
builder.Services.AddSingleton<AnalyticsService>();

// --- Edge/MEC: procesori i telemetrisë ---
builder.Services.AddSingleton<EdgeProcessor>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<EdgeProcessor>());

// --- Field layer: simulatori i OBU-ve ---
var simOptions = builder.Configuration.GetSection("Simulation").Get<SimulationOptions>() ?? new SimulationOptions();
builder.Services.AddSingleton(simOptions);
builder.Services.AddSingleton<BusSimulator>();
if (builder.Configuration.GetValue("Simulation:Enabled", true))
    builder.Services.AddHostedService(sp => sp.GetRequiredService<BusSimulator>());

builder.Services.AddHostedService<TrendRecorder>();

builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
{
    var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
    if (origins.Length > 0) p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().WithExposedHeaders("Server-Timing", "X-Emulated-Network", "X-Emulated-Delay-Ms");
}));
builder.Services.AddProblemDetails();

var app = builder.Build();

// Baza krijohet me skriptet /database/*.sql në SSMS. Opsionale: Database:AutoCreate=true e krijon me EF.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (app.Configuration.GetValue("Database:AutoCreate", false))
        db.Database.EnsureCreated();
    else if (!db.Database.CanConnect())
        app.Logger.LogWarning("SQL Server / baza SmartBusDB nuk arrihet. Ekzekutoni skriptet nga /database në SSMS dhe kontrolloni ConnectionStrings:Default.");
}

app.UseExceptionHandler();
app.UseCors();
app.UseMiddleware<NetworkEmulationMiddleware>();

// Frontend-i React i ndërtuar (npm run build → wwwroot) shërbehet nga i njëjti server.
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapTransitEndpoints();
app.MapPerfEndpoints();
app.MapRadioEndpoints();
app.MapFallback("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Run();
