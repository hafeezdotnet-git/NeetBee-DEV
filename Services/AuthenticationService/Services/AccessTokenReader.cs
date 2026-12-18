using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using iTutor.AuthenticationService.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace iTutor.AuthenticationService.Services;

/// <summary>The rules an access token must meet. Used for API requests and for tokens read in process.</summary>
public static class AccessTokenRules
{
    public static TokenValidationParameters For(JwtOptions jwt) => new()
    {
        ValidateIssuer = true,
        ValidIssuer = jwt.Issuer,
        ValidateAudience = true,
        ValidAudience = jwt.Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
        ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = "unique_name"
    };
}

/// <summary>The user an access token belongs to.</summary>
public sealed record AccessTokenUser(int Id, string UserName);

/// <summary>Validates an access token and returns its user, or null when the token is missing, expired or not valid.</summary>
public interface IAccessTokenReader
{
    AccessTokenUser? Read(string? accessToken);
}

public sealed class AccessTokenReader(IOptions<AuthOptions> options) : IAccessTokenReader
{
    private readonly TokenValidationParameters rules = AccessTokenRules.For(options.Value.Jwt);

    public AccessTokenUser? Read(string? accessToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken)) return null;

        try
        {
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var principal = handler.ValidateToken(accessToken, rules, out _);
            var userName = principal.FindFirstValue(JwtRegisteredClaimNames.UniqueName);
            return int.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) && !string.IsNullOrWhiteSpace(userName)
                ? new AccessTokenUser(id, userName)
                : null;
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
        {
            return null;
        }
    }
}
