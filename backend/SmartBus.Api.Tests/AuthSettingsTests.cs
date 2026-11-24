using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SmartBus.Api.Services;

namespace SmartBus.Api.Tests;

public class AuthSettingsTests
{
    private static AuthSettings Make(string? user = "operator", string? pass = "s3cret", string? key = null)
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Auth:Username"] = user,
            ["Auth:Password"] = pass,
            ["Auth:JwtKey"] = key
        }).Build();
        return new AuthSettings(cfg);
    }

    [Fact]
    public void Validate_accepts_only_exact_credentials()
    {
        var a = Make();
        Assert.True(a.Validate("operator", "s3cret"));
        Assert.False(a.Validate("operator", "S3cret"));
        Assert.False(a.Validate("admin", "s3cret"));
        Assert.False(a.Validate(null, null));
    }

    [Theory]
    [InlineData("", "x")]
    [InlineData("op", "")]
    [InlineData(null, null)]
    public void Login_is_disabled_when_credentials_are_not_configured(string? user, string? pass)
    {
        var a = Make(user, pass);
        Assert.False(a.Enabled);
        Assert.False(a.Validate(user, pass));
    }

    [Fact]
    public void Short_or_missing_key_falls_back_to_a_generated_key()
    {
        Assert.True(Make(key: null).UsesGeneratedKey);
        Assert.True(Make(key: "too-short").UsesGeneratedKey);
        Assert.False(Make(key: new string('k', 40)).UsesGeneratedKey);
    }

    [Fact]
    public async Task Issued_token_validates_and_carries_operator_role()
    {
        var a = Make(key: new string('k', 40));
        var (token, expires) = a.Issue();

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = AuthSettings.Issuer,
            ValidAudience = AuthSettings.Audience,
            IssuerSigningKey = a.Key,
            NameClaimType = "name",
            RoleClaimType = "role"
        });

        Assert.True(result.IsValid);
        Assert.Equal("operator", result.ClaimsIdentity.Name);
        Assert.True(result.ClaimsIdentity.HasClaim("role", AuthSettings.OperatorRole));
        Assert.True(expires > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Token_signed_with_another_key_is_rejected()
    {
        var issuer = Make(key: new string('a', 40));
        var verifier = Make(key: new string('b', 40));
        var (token, _) = issuer.Issue();

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = AuthSettings.Issuer,
            ValidAudience = AuthSettings.Audience,
            IssuerSigningKey = verifier.Key
        });

        Assert.False(result.IsValid);
    }
}
