using ExpandedCore;
using Xunit;

public sealed class KnightBagTests
{
    private static readonly KnightBagRules.Hands Ready = new(true, true, true, 5f, false, false, false, 0);

    [Fact]
    public void It_is_offered_only_when_it_lies_quietly_in_the_hand()
    {
        Assert.Equal(KnightBagRules.Answer.Offer, KnightBagRules.Ask(Ready));
        foreach (var hands in new[]
                 {
                     Ready with { On = false }, Ready with { Shown = false }, Ready with { Holding = false }, Ready with { HeldSeconds = 0.1f },
                     Ready with { Riding = true }, Ready with { Busy = true }, Ready with { OtherPrompt = true },
                 })
            Assert.Equal(KnightBagRules.Answer.Hidden, KnightBagRules.Ask(hands));
    }

    [Fact]
    public void A_second_one_is_refused() => Assert.Equal(KnightBagRules.Answer.Full, KnightBagRules.Ask(Ready with { Stored = 1 }));

    [Theory]
    [InlineData(true, true, 1, false)]
    [InlineData(false, true, 1, true)]
    [InlineData(true, false, 1, true)]
    [InlineData(false, false, 0, false)]
    public void It_comes_back_when_it_cannot_stay(bool on, bool shown, int stored, bool back) =>
        Assert.Equal(back, KnightBagRules.GiveBack(on, shown, stored));

    [Theory]
    [InlineData(true, true, 0f, KnightBagRules.Sight.Seen)]
    [InlineData(false, true, 1f, KnightBagRules.Sight.Wait)]
    [InlineData(false, true, 3f, KnightBagRules.Sight.Missing)]
    [InlineData(false, false, 0.2f, KnightBagRules.Sight.Wait)]
    [InlineData(false, false, 0.6f, KnightBagRules.Sight.Missing)]
    public void An_empty_place_is_noticed(bool seen, bool there, float seconds, KnightBagRules.Sight sight) =>
        Assert.Equal(sight, KnightBagRules.Look(seen, there, seconds));

    [Fact]
    public void It_finds_the_hole_in_the_layout()
    {
        // A full grid with one hole at 0.6, 0.4 and one thing far outside.
        var things = (from x in Enumerable.Range(0, 11) from z in Enumerable.Range(0, 11) select (X: x * 0.1f, Z: z * 0.1f))
            .Where(t => MathF.Abs(t.X - 0.6f) > 0.15f || MathF.Abs(t.Z - 0.4f) > 0.15f).Append((X: 40f, Z: 0f)).ToList();
        var spot = KnightBagRules.FreeSpot(things);
        Assert.InRange(spot.X, 0.55f, 0.65f);
        Assert.InRange(spot.Z, 0.35f, 0.45f);
        Assert.InRange(spot.Room, 0.17f, 0.21f);
    }

    [Fact]
    public void Nothing_there_is_no_problem()
    {
        Assert.True(KnightBagRules.FreeSpot(Array.Empty<(float, float)>()).Room > 0f);
        Assert.True(KnightBagRules.FreeSpot(new[] { (1f, 1f) }).Room >= 0f);
    }

    [Fact]
    public void It_never_gets_larger_or_tiny()
    {
        Assert.Equal(1f, KnightBagRules.Scale(0.3f, 0.3f));
        Assert.Equal(0.45f, KnightBagRules.Scale(0.6f, 0.05f));
    }
}
