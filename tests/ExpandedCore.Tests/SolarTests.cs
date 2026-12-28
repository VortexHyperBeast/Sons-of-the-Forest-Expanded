using Xunit;

namespace ExpandedCore.Tests;

public sealed class SolarTests
{
    [Theory]
    [InlineData(SolarHum.AsInGame, 1f)]
    [InlineData(SolarHum.Quieter10, 0.3162f)]
    [InlineData(SolarHum.Quieter20, 0.1f)]
    [InlineData(SolarHum.Quieter30, 0.0316f)]
    [InlineData(SolarHum.Quieter40, 0.01f)]
    [InlineData(SolarHum.Silent, 0f)]
    public void Levels_are_decibels(SolarHum hum, float factor) => Assert.Equal(factor, SolarVolume.Factor(hum), 4);

    [Fact]
    public void Unknown_setting_is_the_default()
    {
        Assert.Equal(SolarHum.Quieter30, SolarVolume.Parse("loud"));
        Assert.Equal(SolarHum.Quieter30, SolarVolume.Parse("17"));
        Assert.Equal(SolarHum.Silent, SolarVolume.Parse("silent"));
    }

    [Fact]
    public void Never_lowered_twice_and_back_to_the_games_volume()
    {
        var book = new VolumeBook();
        var volume = book.Apply(1, 0.8f, 0.1f);
        Assert.Equal(0.08f, volume, 4);
        Assert.Equal(0.08f, book.Apply(1, volume, 0.1f), 4);
        Assert.Equal(0.8f, book.Apply(1, volume, 1f), 4);
    }

    [Fact]
    public void Silent_keeps_the_games_volume()
    {
        var book = new VolumeBook();
        Assert.Equal(0f, book.Apply(1, 1f, 0f));
        Assert.Equal(1f, book.Apply(1, 0f, 1f));
    }

    [Fact]
    public void A_volume_set_by_the_game_is_its_new_own()
    {
        var book = new VolumeBook();
        book.Apply(1, 1f, 0.1f);
        Assert.Equal(0.05f, book.Apply(1, 0.5f, 0.1f), 4);
        Assert.Equal(0.5f, book.Game(1), 4);
    }
}
