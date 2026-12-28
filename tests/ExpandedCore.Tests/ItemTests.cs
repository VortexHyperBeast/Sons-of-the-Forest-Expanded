using Xunit;

namespace ExpandedCore.Tests;

public class ItemTests
{
    [Theory]
    [InlineData(100, "Game", 100)]
    [InlineData(100, "1.5x", 150)]
    [InlineData(100, "5x", 500)]
    [InlineData(400, "5x", 1000)]
    [InlineData(1500, "3x", 1500)]
    [InlineData(0, "5x", 0)]
    public void The_limit_is_never_below_the_games_and_capped(int game, string choice, int expected) =>
        Assert.Equal(expected, ItemLimitRules.Limit(game, choice));

    [Fact]
    public void Frame_times_are_summed_up()
    {
        var stats = new FrameStats();
        stats.Add(0.01f);
        stats.Add(0.03f);
        Assert.StartsWith("average 20.00 ms, median 30.00", stats.Describe());
    }
}
