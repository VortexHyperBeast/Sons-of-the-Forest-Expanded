using Xunit;

namespace ExpandedCore.Tests;

public sealed class TurnsTests
{
    private const float Frame = 1f / 30f;

    private static List<int> Run(Turns turns, int frames, Func<int, float> rest) =>
        Enumerable.Range(0, frames).Where(i => turns.Due(100f + i * Frame, rest(i))).ToList();

    [Fact]
    public void Without_rest_it_has_every_frame() => Assert.Equal(60, Run(new Turns(3), 60, _ => 0f).Count);

    [Fact]
    public void A_resting_one_is_called_as_often_as_it_asks()
    {
        for (var number = 0; number < 8; number++)
        {
            var turns = Run(new Turns(number), 300, _ => 0.1f);
            Assert.Equal(0, turns[0]);
            Assert.InRange(turns.Count, 70, 102);
            Assert.All(turns.Zip(turns.Skip(1)), pair => Assert.InRange(pair.Second - pair.First, 1, 4));
        }
    }

    [Fact]
    public void Waking_up_counts_at_once_and_does_not_wait_for_the_rest()
    {
        var turns = Run(new Turns(0), 40, i => i < 21 ? 1f : 0f);
        Assert.Equal(Enumerable.Range(21, 19).Prepend(0), turns);
    }

    [Fact]
    public void Not_all_of_them_wake_up_in_the_same_frame()
    {
        var all = Enumerable.Range(0, 40).SelectMany(n => Run(new Turns(n), 90, _ => 0.2f).Where(i => i > 10)).GroupBy(i => i).ToList();
        Assert.True(all.Max(g => g.Count()) <= 20, $"{all.Max(g => g.Count())} at once");
    }

    [Fact]
    public void A_clock_that_starts_again_does_not_stop_it()
    {
        var turns = new Turns(1);
        Assert.True(turns.Due(500f, 0.1f));
        Assert.True(turns.Due(1f, 0.1f));
    }

    [Fact]
    public void A_text_is_only_worked_out_when_it_changes()
    {
        var read = 0;
        var level = new Remembered<Cunning>(text =>
        {
            read++;
            return Tactics.Parse(text);
        });
        Assert.Equal(Cunning.Brutal, level.Of("Brutal"));
        Assert.Equal(Cunning.Brutal, level.Of(new string("Brutal")));
        Assert.Equal(1, read);
        Assert.Equal(Tactics.Parse(null), level.Of(null));
        Assert.Equal(Tactics.Parse(null), level.Of(null));
        Assert.Equal(2, read);
        Assert.Equal(Cunning.Off, level.Of("Off"));
    }
}
