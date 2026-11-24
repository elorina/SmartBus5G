using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace SmartBus.Api.Services;

/// <summary>
/// Autentikimi i operatorit me JWT. Kredencialet dhe çelësi vijnë nga konfigurimi
/// (Auth:Username, Auth:Password, Auth:JwtKey) – variabla mjedisi ose user-secrets në prodhim.
/// Nëse Username/Password mungojnë, hyrja çaktivizohet dhe rrugët e mbrojtura kthejnë 401.
/// </summary>
public sealed class AuthSettings
{
    public const string Issuer = "SmartBus.Api";
    public const string Audience = "SmartBus.Operators";
    public const string OperatorRole = "operator";
    public const string OperatorPolicy = "Operator";

    private readonly string _username;
    private readonly byte[] _passwordHash;

    public SymmetricSecurityKey Key { get; }
    public TimeSpan Lifetime { get; }
    public bool Enabled { get; }
    public bool UsesGeneratedKey { get; }

    public AuthSettings(IConfiguration cfg)
    {
        _username = cfg["Auth:Username"] ?? "";
        var password = cfg["Auth:Password"] ?? "";
        _passwordHash = SHA256.HashData(Encoding.UTF8.GetBytes(password));
        Enabled = _username.Length > 0 && password.Length > 0;

        var jwtKey = cfg["Auth:JwtKey"];
        if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32)
        {
            // Pa çelës të konfiguruar: çelës i rastësishëm për procesin (tokenat skadojnë me rinisjen).
            Key = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));
            UsesGeneratedKey = true;
        }
        else
        {
            Key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        }
        Lifetime = TimeSpan.FromMinutes(cfg.GetValue("Auth:TokenMinutes", 480));
    }

    public bool Validate(string? username, string? password)
    {
        if (!Enabled) return false;
        var userOk = CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(username ?? "")),
            SHA256.HashData(Encoding.UTF8.GetBytes(_username)));
        var passOk = CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(password ?? "")), _passwordHash);
        return userOk & passOk;
    }

    public (string Token, DateTimeOffset ExpiresAt) Issue()
    {
        var expires = DateTimeOffset.UtcNow.Add(Lifetime);
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Expires = expires.UtcDateTime,
            Subject = new ClaimsIdentity(new[]
            {
                new Claim("name", _username),
                new Claim("role", OperatorRole)
            }),
            SigningCredentials = new SigningCredentials(Key, SecurityAlgorithms.HmacSha256)
        });
        return (token, expires);
    }
}
