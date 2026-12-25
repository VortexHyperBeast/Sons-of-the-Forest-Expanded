using ExpandedCore;
using Xunit;

public class FlashlightTests
{
    [Fact]
    public void WiderButNeverAbsurdOrNarrower()
    {
        Assert.Equal(87f, FlashlightRules.Angle(60f, 1.45f), 3);
        Assert.Equal(115f, FlashlightRules.Angle(100f, 2f));
        Assert.Equal(130f, FlashlightRules.Angle(130f, 1.45f));
        Assert.Equal(60f, FlashlightRules.Angle(60f, 0.2f));
    }

    [Fact]
    public void ExtraBrightnessOnlyFartherAway()
    {
        Assert.Equal(1f, FlashlightRules.Boost(2.2f, 0.5f));
        Assert.Equal(2.2f, FlashlightRules.Boost(2.2f, 20f), 3);
        Assert.InRange(FlashlightRules.Boost(2.2f, 4f), 1.1f, 2.1f);
        Assert.Equal(1f, FlashlightRules.Boost(0f, 20f));
    }

    [Fact]
    public void SoftEdgeRangeAndLumen()
    {
        Assert.Equal(30f, FlashlightRules.InnerPercent(80f));
        Assert.Equal(10f, FlashlightRules.InnerPercent(10f));
        Assert.Equal(48f, FlashlightRules.Range(30f, 1.6f), 3);
        Assert.Equal(1f, FlashlightRules.ConeFix(60f, 60f), 3);
        Assert.True(FlashlightRules.ConeFix(60f, 90f) > 2f);
    }
}
