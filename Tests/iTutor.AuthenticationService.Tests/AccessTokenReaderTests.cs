using iTutor.AuthenticationService.Configuration;
using iTutor.AuthenticationService.Entities;
using iTutor.AuthenticationService.Services;
using Microsoft.Extensions.Options;

namespace iTutor.AuthenticationService.Tests;

public sealed class AccessTokenReaderTests
{
    private static IOptions<AuthOptions> Options(char key) => Microsoft.Extensions.Options.Options.Create(new AuthOptions
    {
        Jwt = new JwtOptions { Issuer = "NeetBee", Audience = "NeetBeeClients", SigningKey = new string(key, 40) }
    });

    private static string Token(char key) => new TokenService(Options(key)).CreateAccessToken(new User { Id = 7, UserName = "asha" });

    [Fact]
    public void Reads_the_user_from_a_valid_token() =>
        Assert.Equal(new AccessTokenUser(7, "asha"), new AccessTokenReader(Options('a')).Read(Token('a')));

    [Fact]
    public void Rejects_a_token_signed_with_another_key() =>
        Assert.Null(new AccessTokenReader(Options('a')).Read(Token('b')));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    public void Rejects_missing_or_malformed_tokens(string? token) =>
        Assert.Null(new AccessTokenReader(Options('a')).Read(token));
}
