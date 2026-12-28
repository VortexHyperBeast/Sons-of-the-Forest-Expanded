using ExpandedCore;
using Xunit;

namespace ExpandedCore.Tests;

public class IceRulesTests
{
    private static IceRules.Change Run(IceRules.Ice ice, float seconds, bool winter, bool fire, ref bool frozen)
    {
        var last = IceRules.Change.None;
        for (var t = 0f; t < seconds; t += 2f)
        {
            var change = IceRules.Step(ice, 2f, winter, fire, frozen);
            if (change == IceRules.Change.None)
                continue;
            last = change;
            frozen = change == IceRules.Change.Freeze;
        }

        return last;
    }

    [Fact]
    public void MeltsAfterAWhileNotAtOnceAndFreezesAgain()
    {
        var ice = new IceRules.Ice();
        var frozen = true;
        Run(ice, IceRules.MeltSeconds - 4f, true, true, ref frozen);
        Assert.True(frozen);
        Run(ice, 6f, true, true, ref frozen);
        Assert.False(frozen);
        Run(ice, IceRules.RefreezeSeconds - 4f, true, false, ref frozen);
        Assert.False(frozen);
        Run(ice, 6f, true, false, ref frozen);
        Assert.True(frozen);
    }

    [Fact]
    public void NeverFreezesOutsideWinterOrWhatItDidNotMelt()
    {
        var ice = new IceRules.Ice { Melted = true };
        var frozen = false;
        Assert.Equal(IceRules.Change.None, Run(ice, 1000f, false, false, ref frozen));
        Assert.False(ice.Melted);
        Assert.Equal(IceRules.Change.None, Run(ice, 1000f, true, false, ref frozen));
    }

    [Fact]
    public void SnowFillsOnlyWhatTheGameDoesNot()
    {
        Assert.Equal(5f, IceRules.Snow(5f, -1f, 10f, 60f));
        Assert.Equal(6f, IceRules.Snow(5f, 5f, 10f, IceRules.FillSeconds / 10f));
        Assert.Equal(5f, IceRules.Snow(5f, 4f, 10f, 60f));
        Assert.Equal(10f, IceRules.Snow(9.9f, 9.9f, 10f, 600f));
    }

    [Fact]
    public void MeltedIceSurvivesSavingAndLoading()
    {
        var all = new Dictionary<string, IceRules.Ice> { [IceRules.Key(1.04f, 2f, -3f)] = new() { Melted = true }, ["4.0,4.0,4.0"] = new() };
        var back = IceRules.Read(IceRules.Write(all));
        Assert.Equal(new[] { "1.0,2.0,-3.0" }, back.Keys);
        // The game froze it while loading.
        Assert.Equal(IceRules.Change.Thaw, IceRules.Step(back.Values.First(), 2f, true, false, true));
    }
}
