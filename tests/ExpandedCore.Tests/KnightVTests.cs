using ExpandedCore;
using Xunit;

public class KnightVTests
{
    [Fact]
    public void Without_strength_or_switched_off_the_game_counts()
    {
        Assert.Equal(KnightVRules.Grip.Game, KnightVRules.For(0, 100, 100));
        Assert.Equal(KnightVRules.Grip.Game, KnightVRules.For(30, 100, 0));
    }

    [Fact]
    public void Grows_with_strength_up_to_the_full_level()
    {
        var half = KnightVRules.For(15, 100, 100);
        var full = KnightVRules.For(30, 100, 100);
        Assert.True(half.Hit > 1f && half.Hit < full.Hit);
        Assert.Equal(full, KnightVRules.For(90, 100, 100));
        Assert.Equal(1.6f, full.Hit, 3);
        Assert.Equal(1.5f, full.Air, 3);
    }

    [Fact]
    public void A_lower_top_level_counts_as_full() => Assert.Equal(KnightVRules.For(30, 100, 100), KnightVRules.For(20, 20, 100));

    [Fact]
    public void The_setting_scales_and_is_limited()
    {
        Assert.Equal(1.3f, KnightVRules.For(30, 100, 50).Hit, 3);
        Assert.Equal(KnightVRules.For(30, 100, 200), KnightVRules.For(30, 100, 999));
    }
}
