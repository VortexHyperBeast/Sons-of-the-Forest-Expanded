using ExpandedCore;
using Xunit;

public sealed class KidnapTests
{
    [Fact]
    public void The_kidnapper_lets_go_when_hurt_or_caught()
    {
        Assert.True(KidnapRules.LetsGo(true, 0.4f, 30f, 30f));
        Assert.True(KidnapRules.LetsGo(true, 0f, 2f, 3f));
        Assert.False(KidnapRules.LetsGo(true, 0.1f, 10f, 9f));
    }

    [Fact]
    public void On_his_way_out_of_a_fight_a_player_next_to_him_does_not_stop_him()
    {
        Assert.False(KidnapRules.LetsGo(false, 0f, 1f, 26f));
        Assert.True(KidnapRules.LetsGo(false, 0f, 20f, 2f));
        Assert.True(KidnapRules.LetsGo(false, 0.4f, 20f, 20f));
        Assert.True(KidnapRules.Prefers(18f, 20f) < KidnapRules.Prefers(6f, 2f));
    }

    [Fact]
    public void He_is_gone_when_nobody_follows()
    {
        Assert.False(KidnapRules.IsAway(10f, 60f));
        Assert.True(KidnapRules.IsAway(50f, 5f));
        Assert.False(KidnapRules.IsAway(30f, 10f));
        Assert.True(KidnapRules.IsAway(30f, 30f));
        Assert.True(KidnapRules.IsAway(10f, 100f));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0, 40f)]
    [InlineData(1, 40f, 160f, 900f)]
    [InlineData(2, 900f, 40f, 160f)]
    [InlineData(1, 40f, 100f, 60f)]
    public void They_choose_a_camp_that_is_worth_a_way(int expected, params float[] metres) => Assert.Equal(expected, KidnapRules.Camp(metres));

    [Fact]
    public void Where_he_is_held_is_saved_but_not_the_dragging()
    {
        var captive = new Captive();
        captive.Hold(2, 10.5f, 20f, -30f, 100f);
        captive.Guarded = true;
        var read = Captive.Read(captive.ToString());
        Assert.Equal((Captivity.Held, 2, 10.5f, -30f, 100f, true), (read.State, read.Tribe, read.X, read.Z, read.Since, read.Guarded));
        Assert.Equal((11f, -30f), Captive.PlaceOf(read.Place).GetValueOrDefault());
        read.Free(150f);
        Assert.Equal(270f, Captive.Read(read.ToString()).NextAt);
        Assert.Null(Captive.PlaceOf(read.Place));
        captive.Drag(1, 5f);
        Assert.Equal(Captivity.Free, Captive.Read(captive.ToString()).State);
        foreach (var text in new[] { null, "", "1|2|1|a|b|c|d|e|1", "1|2|-1|0|0|0|0|0|0" })
            Assert.Equal(Captivity.Free, Captive.Read(text).State);
    }

    [Fact]
    public void Hatred_makes_it_more_likely()
    {
        Assert.Equal(0.25f, KidnapRules.Chance(0f));
        Assert.Equal(0.75f, KidnapRules.Chance(100f));
    }
}
