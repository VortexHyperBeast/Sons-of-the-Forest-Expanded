using ExpandedCore;
using Xunit;

public class HandsTests
{
    private static List<(float, HandsWatch.Verdict)> Run(HandsWatch watch, float from, float to, Func<float, (bool Busy, int Waiting, bool Swims, bool Held)> what)
    {
        var said = new List<(float, HandsWatch.Verdict)>();
        for (var t = from; t <= to; t += 0.5f)
        {
            var (busy, waiting, swims, held) = what(t);
            if (watch.Step(t, busy, waiting, swims, held) is not HandsWatch.Verdict.Fine and var verdict)
                said.Add((t, verdict));
        }

        return said;
    }

    [Fact]
    public void AnItemThatNeverArrivesIsStuck()
    {
        var said = Run(new HandsWatch(), 100f, 112.5f, _ => (true, 413, false, false));
        Assert.Equal((112f, HandsWatch.Verdict.Stuck), Assert.Single(said));
    }

    [Fact]
    public void OneItemAfterTheOtherIsNotStuck() =>
        Assert.DoesNotContain(Run(new HandsWatch(), 0f, 60f, t => (true, 1 + (int)(t / 8f), false, false)), s => s.Item2 == HandsWatch.Verdict.Stuck);

    [Fact]
    public void ALongRideIsOnlyMentionedOnce()
    {
        // The Knight V: taken in hand, then ridden for minutes.
        var said = Run(new HandsWatch(), 0f, 300f, t => (true, t < 3f ? 630 : 0, false, false));
        Assert.Equal(HandsWatch.Verdict.Remarkable, Assert.Single(said).Item2);
    }

    [Fact]
    public void BusySinceTheWaterIsStuck()
    {
        var said = Run(new HandsWatch(), 0f, 34f, t => (t >= 3f, 0, t is >= 2.5f and < 4f, false));
        Assert.Equal((33f, HandsWatch.Verdict.Stuck), said.Last());
    }

    [Fact]
    public void AGliderThatEndsInTheWaterIsNot() =>
        Assert.DoesNotContain(Run(new HandsWatch(), 0f, 90f, t => (true, 0, t > 40f, false)), s => s.Item2 == HandsWatch.Verdict.Stuck);

    [Fact]
    public void ASceneThatHoldsThePlayerIsNot() =>
        Assert.DoesNotContain(Run(new HandsWatch(), 0f, 90f, t => (t > 1f, 0, t < 1f, true)), s => s.Item2 == HandsWatch.Verdict.Stuck);

    [Fact]
    public void BeingFreeForAMomentStartsAgain() =>
        Assert.Empty(Run(new HandsWatch(), 0f, 40f, t => (t % 10f != 0f, 5, false, false)));
}
