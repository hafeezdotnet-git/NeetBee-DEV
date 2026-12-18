using iTutor.Common.Validation;

namespace iTutor.Common.Tests;

public sealed class ProfileRulesTests
{
    [Theory]
    [InlineData("9876543210", "9876543210")]
    [InlineData("6000000001", "6000000001")]
    [InlineData("98765 43210", "9876543210")]
    [InlineData("98765-43210", "9876543210")]
    public void Valid_mobile_numbers_are_accepted(string input, string expected)
    {
        Assert.Null(ProfileRules.ValidateMobile(input, out var mobile));
        Assert.Equal(expected, mobile);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("999999999999")]   // 12 digits
    [InlineData("987654321")]      // 9 digits
    [InlineData("98765432100")]    // 11 digits
    [InlineData("+919876543210")]  // country code
    [InlineData("09876543210")]    // leading 0
    [InlineData("5876543210")]     // must start with 6-9
    [InlineData("1234567890")]
    [InlineData("9999999999")]     // same digit repeated
    [InlineData("98765abcde")]
    [InlineData("９８７６５４３２１０")] // full-width digits
    public void Invalid_mobile_numbers_are_rejected(string? input)
    {
        Assert.NotNull(ProfileRules.ValidateMobile(input, out var mobile));
        Assert.Equal(string.Empty, mobile);
    }

    [Theory]
    [InlineData("9876543210", true)]
    [InlineData("98765 43210", false)] // stored numbers must already be normalised
    [InlineData("919876543210", false)]
    [InlineData(null, false)]
    public void IsValidMobile_checks_stored_numbers(string? stored, bool expected) =>
        Assert.Equal(expected, ProfileRules.IsValidMobile(stored));

    [Theory]
    [InlineData("500001", true)]
    [InlineData("110 001", true)]
    [InlineData("050001", false)]
    [InlineData("50001", false)]
    [InlineData("5000011", false)]
    [InlineData("50000a", false)]
    public void Pin_codes(string input, bool valid) =>
        Assert.Equal(valid, ProfileRules.ValidatePin(input, out _) is null);

    [Theory]
    [InlineData("Hafeez", true)]
    [InlineData("  Mohammed   Pasha ", true)]
    [InlineData("D'Souza-Pasha", true)]
    [InlineData("R2D2", false)]
    [InlineData("<script>", false)]
    [InlineData("", false)]
    public void Names(string input, bool valid) =>
        Assert.Equal(valid, ProfileRules.ValidateName(input, "first name", out _) is null);

    [Fact]
    public void Names_are_trimmed_and_spaces_collapsed()
    {
        ProfileRules.ValidateName("  Mohammed   Pasha ", "first name", out var name);
        Assert.Equal("Mohammed Pasha", name);
    }

    [Theory]
    [InlineData("Hyderabad", true)]
    [InlineData("Dadra and Nagar Haveli and Daman and Diu", true)]
    [InlineData("12", false)]
    [InlineData("H", false)]
    public void Places(string input, bool valid) =>
        Assert.Equal(valid, ProfileRules.ValidatePlace(input, "city", out _) is null);

    [Theory]
    [InlineData("12-3, Main Road, Surram", true)]
    [InlineData("12345", false)]
    [InlineData("Road", false)]
    [InlineData("<b>House</b> 12", false)]
    public void Addresses(string input, bool valid) =>
        Assert.Equal(valid, ProfileRules.ValidateAddress(input, out _) is null);
}
