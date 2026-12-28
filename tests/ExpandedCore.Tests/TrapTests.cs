using ExpandedCore;
using Xunit;

public sealed class TrapTests
{
    /// <summary>Runs a round for some seconds; what the host sees may change on the way.</summary>
    private static List<(int Key, float At)> Run(TrapRound round, float from, float to, Func<int, float, TrapSight> see)
    {
        var resets = new List<(int, float)>();
        for (var now = from; now <= to; now += 0.05f)
        {
            if (round.Next(now, out var key) && round.Seen(key, see(key, now), now))
                resets.Add((key, now));
        }

        return resets;
    }

    [Fact]
    public void Every_sprung_trap_is_reset_once()
    {
        var round = new TrapRound();
        round.Begin(new[] { 1, 2, 3 }, 0f);
        Assert.Equal(new[] { 1, 2, 3 }, Run(round, 0f, 300f, (_, _) => TrapSight.Ready).Select(r => r.Key));
        Assert.Equal(0, round.Count);
    }

    [Fact]
    public void Resets_are_spread_over_time()
    {
        var round = new TrapRound();
        round.Begin(Enumerable.Range(0, 20), 0f);
        var times = Run(round, 0f, 60f, (_, _) => TrapSight.Ready).Select(r => r.At).ToList();
        Assert.Equal(20, times.Count);
        Assert.All(times.Zip(times.Skip(1)), t => Assert.True(t.Second - t.First > 0.09f));
    }

    [Theory]
    [InlineData(TrapSight.Set)]
    [InlineData(TrapSight.HoldsCatch)]
    [InlineData(TrapSight.Gone)]
    public void These_are_left_alone_for_good(TrapSight sight)
    {
        var round = new TrapRound();
        round.Begin(new[] { 1 }, 0f);
        // Later it would be ready: it was set by hand and went off again, or the animal was taken.
        Assert.Empty(Run(round, 0f, 300f, (_, now) => now < 1f ? sight : TrapSight.Ready));
        Assert.Equal(0, round.Count);
    }

    [Theory]
    [InlineData(TrapSight.InTheWay)]
    [InlineData(TrapSight.Running)]
    public void Waits_until_nothing_is_in_the_way(TrapSight sight)
    {
        var round = new TrapRound();
        round.Begin(new[] { 1, 2 }, 0f);
        var resets = Run(round, 0f, 60f, (key, now) => key == 1 && now < 10f ? sight : TrapSight.Ready);
        Assert.Equal(new[] { 2, 1 }, resets.Select(r => r.Key));
        Assert.True(resets[0].At < 1f);
        Assert.InRange(resets[1].At, 10f, 11f);
    }

    [Fact]
    public void Reset_by_hand_while_waiting_ends_it()
    {
        var round = new TrapRound();
        round.Begin(new[] { 1 }, 0f);
        Assert.Empty(Run(round, 0f, 60f, (_, now) => now < 5f ? TrapSight.InTheWay : now < 10f ? TrapSight.Set : TrapSight.Ready));
    }

    [Fact]
    public void Reset_by_hand_and_sprung_again_between_two_looks_stays_sprung()
    {
        var round = new TrapRound();
        round.Begin(new[] { 1, 2 }, 0f);
        Assert.Empty(Run(round, 0f, 5f, (_, _) => TrapSight.InTheWay));
        round.Drop(1);
        Assert.Equal(new[] { 2 }, Run(round, 5f, 60f, (_, _) => TrapSight.Ready).Select(r => r.Key));
        round.Begin(new[] { 1 }, 100f);
        Assert.Single(Run(round, 100f, 110f, (_, _) => TrapSight.Ready));
    }

    [Fact]
    public void Gives_up_until_the_next_night()
    {
        var round = new TrapRound();
        round.Begin(new[] { 1 }, 0f);
        Assert.Empty(Run(round, 0f, 300f, (_, now) => now < 200f ? TrapSight.InTheWay : TrapSight.Ready));
        Assert.Equal(0, round.Count);
        round.Begin(new[] { 1 }, 400f);
        Assert.Single(Run(round, 400f, 410f, (_, _) => TrapSight.Ready));
    }

    [Theory]
    [InlineData(22, 30, true)]
    [InlineData(22, 23, true)]
    [InlineData(22, 22.2, false)]
    [InlineData(22, 22, false)]
    [InlineData(22, 8, false)]
    public void Only_real_sleep_counts(double from, double to, bool slept) => Assert.Equal(slept, TrapRound.Slept(from, to));
}
