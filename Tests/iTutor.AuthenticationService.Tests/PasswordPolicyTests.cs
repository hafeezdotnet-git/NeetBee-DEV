using iTutor.AuthenticationService.Services;

namespace iTutor.AuthenticationService.Tests;

public sealed class PasswordPolicyTests
{
    [Theory]
    [InlineData("Passw0rd")]
    [InlineData("12345678a")]
    public void Accepts_a_letter_and_a_number_at_minimum_length(string password) =>
        Assert.Null(PasswordPolicy.Validate(password));

    [Theory]
    [InlineData("Pass0rd")]
    [InlineData("password")]
    [InlineData("12345678")]
    public void Rejects_short_or_single_type_passwords(string password) =>
        Assert.NotNull(PasswordPolicy.Validate(password));

    [Fact]
    public void Enforces_the_maximum_length()
    {
        Assert.Null(PasswordPolicy.Validate("1" + new string('a', 127)));
        Assert.NotNull(PasswordPolicy.Validate("1" + new string('a', 128)));
    }
}
