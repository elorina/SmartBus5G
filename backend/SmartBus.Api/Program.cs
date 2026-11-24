using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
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

// --- Autentikimi i operatorit (JWT) ---
var authSettings = new AuthSettings(builder.Configuration);
builder.Services.AddSingleton(authSettings);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = AuthSettings.Issuer,
            ValidAudience = AuthSettings.Audience,
            IssuerSigningKey = authSettings.Key,
            NameClaimType = "name",
            RoleClaimType = "role",
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthSettings.OperatorPolicy, p => p.RequireRole(AuthSettings.OperatorRole));

var app = builder.Build();

if (string.IsNullOrWhiteSpace(app.Configuration["Telemetry:ApiKey"]))
    app.Logger.LogWarning("Telemetry:ApiKey nuk është vendosur: /api/telemetry dhe /api/admin/* kthejnë 401. Vendose me variabël mjedisi Telemetry__ApiKey ose user-secrets.");
if (!authSettings.Enabled)
    app.Logger.LogWarning("Auth:Username / Auth:Password nuk janë vendosur: hyrja e operatorit është e çaktivizuar.");
else if (authSettings.UsesGeneratedKey)
    app.Logger.LogWarning("Auth:JwtKey mungon ose është <32 karaktere: përdoret çelës i përkohshëm (tokenat skadojnë me rinisjen).");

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
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<NetworkEmulationMiddleware>();

// Frontend-i React i ndërtuar (npm run build → wwwroot) shërbehet nga i njëjti server.
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapAuthEndpoints();
app.MapTransitEndpoints();
app.MapPerfEndpoints();
app.MapRadioEndpoints();
app.MapFallback("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Run();
