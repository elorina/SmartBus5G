using System.Security.Claims;
using SmartBus.Api.Services;

namespace SmartBus.Api.Endpoints;

public static class AuthEndpoints
{
    public sealed record LoginRequest(string? Username, string? Password);

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth");

        auth.MapPost("/login", async (LoginRequest req, AuthSettings settings) =>
        {
            if (!settings.Enabled)
                return Results.Json(new { error = "Hyrja nuk është e konfiguruar (Auth:Username / Auth:Password)." }, statusCode: 503);

            if (!settings.Validate(req.Username, req.Password))
            {
                await Task.Delay(500); // ngadalëson provat e shpeshta
                return Results.Json(new { error = "Emri ose fjalëkalimi është i gabuar." }, statusCode: 401);
            }

            var (token, expiresAt) = settings.Issue();
            return Results.Ok(new { token, expiresAt, role = AuthSettings.OperatorRole });
        });

        // Kontrollon nëse token-i ruajtur në klient është ende i vlefshëm.
        auth.MapGet("/me", (ClaimsPrincipal user) =>
                Results.Ok(new { name = user.Identity?.Name, role = AuthSettings.OperatorRole }))
            .RequireAuthorization(AuthSettings.OperatorPolicy);
    }
}
