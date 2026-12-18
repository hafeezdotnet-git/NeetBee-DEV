using iTutor.Common.Architecture;
using Microsoft.Extensions.Configuration;

namespace iTutor.Common.Tests;

public sealed class ArchitectureSettingsTests
{
    [Theory]
    [InlineData("Y")]
    [InlineData("YES")]
    [InlineData("TRUE")]
    [InlineData("y")]
    [InlineData("Yes")]
    [InlineData(" true ")]
    public void Yes_values_select_three_tier(string value) =>
        Assert.Equal(ArchitectureMode.ThreeTier, ArchitectureSettings.Parse(value));

    [Theory]
    [InlineData("N")]
    [InlineData("NO")]
    [InlineData("FALSE")]
    [InlineData("n")]
    [InlineData("No")]
    [InlineData(" false ")]
    public void No_values_select_microservices(string value) =>
        Assert.Equal(ArchitectureMode.Microservices, ArchitectureSettings.Parse(value));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1")]
    [InlineData("YEP")]
    [InlineData("EXISTING")]
    public void Missing_or_invalid_values_keep_the_existing_architecture(string? value) =>
        Assert.Equal(ArchitectureMode.Existing, ArchitectureSettings.Parse(value));

    [Fact]
    public void Missing_section_is_not_recognised()
    {
        var settings = ArchitectureSettings.From(new ConfigurationBuilder().Build());

        Assert.Equal(ArchitectureMode.Existing, settings.Mode);
        Assert.False(settings.IsRecognised);
        Assert.Null(settings.ConfiguredValue);
    }

    [Fact]
    public void A_later_source_overrides_appsettings()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [ArchitectureSettings.ConfigurationKey] = "Y" })
            .AddInMemoryCollection(new Dictionary<string, string?> { [ArchitectureSettings.ConfigurationKey] = "N" })
            .Build();

        Assert.Equal(ArchitectureMode.Microservices, ArchitectureSettings.From(configuration).Mode);
    }
}
