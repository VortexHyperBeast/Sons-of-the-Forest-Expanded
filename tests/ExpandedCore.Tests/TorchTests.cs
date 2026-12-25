using Xunit;

namespace ExpandedCore.Tests;

public sealed class TorchTests
{
    private readonly TorchFlame _flame = new();
    private float _now = 100f;

    private List<FlameStep> Run(float seconds, bool held = true, bool wet = false)
    {
        var steps = new List<FlameStep>();
        for (var end = _now + seconds; _now < end; _now += 0.1f)
        {
            var step = _flame.Update(_now, held, wet);
            if (step != FlameStep.None)
                steps.Add(step);
        }

        return steps;
    }

    [Fact]
    public void It_is_struck_once_and_then_burns_for_ever()
    {
        Assert.Equal(new[] { FlameStep.Strike }, Run(TorchFlame.StrikeTime - 0.3f));
        Assert.False(_flame.Lit);
        Assert.Equal(new[] { FlameStep.Light }, Run(0.6f));
        Assert.Empty(Run(2000f));
        Assert.True(_flame.Lit);
    }

    [Fact]
    public void After_a_short_break_it_goes_on_at_once()
    {
        Run(3f);
        Run(5f, held: false);
        Assert.False(_flame.Lit);
        Assert.Equal(new[] { FlameStep.Light }, Run(0.2f));
    }

    [Fact]
    public void After_a_long_break_or_when_stored_away_it_is_lit_again()
    {
        Run(3f);
        Run(TorchFlame.ShortBreak + 2f, held: false);
        Assert.Equal(new[] { FlameStep.Strike, FlameStep.Light }, Run(3f));
        _flame.PutAway();
        Run(1f, held: false);
        Assert.Equal(new[] { FlameStep.Strike, FlameStep.Light }, Run(3f));
    }

    [Fact]
    public void Water_puts_it_out_and_it_is_lit_again_afterwards()
    {
        Run(3f);
        Assert.Equal(new[] { FlameStep.Out }, Run(5f, wet: true));
        Assert.Equal(new[] { FlameStep.Strike, FlameStep.Light }, Run(3f));
        Run(1f, held: false, wet: true);
        Assert.Equal(new[] { FlameStep.Strike, FlameStep.Light }, Run(3f));
    }

    [Fact]
    public void The_list_of_players_survives_the_way_and_nonsense()
    {
        var text = TorchList.Pack(new[] { (7ul, TorchList.Burns), (3ul, TorchList.Held), (9ul, "") });
        Assert.Equal("3:0;7:1", text);
        var back = TorchList.Unpack(text);
        Assert.Equal(2, back.Count);
        Assert.True(back[7]);
        Assert.False(back[3]);
        Assert.Empty(TorchList.Unpack(null));
        Assert.Empty(TorchList.Unpack("x:1;-4:1;5"));
        Assert.False(TorchList.IsState("2"));
    }
}
