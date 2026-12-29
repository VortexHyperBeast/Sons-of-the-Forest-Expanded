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
    public void It_lies_beside_the_bag_when_that_is_free()
    {
        var bag = from x in Enumerable.Range(0, 11) from y in Enumerable.Range(0, 9) select (X: x * 0.1f, Y: 0.35f + y * 0.08f);
        var spot = KnightBagRules.SpotInView(bag.ToList(), 1.78f);
        Assert.Equal((0.13f, 0.14f), (spot.X, spot.Y));
        Assert.Equal((0.13f, 0.14f), Of(KnightBagRules.SpotInView(Array.Empty<(float, float)>(), 1.78f)));
    }

    [Fact]
    public void Else_it_takes_the_most_room_in_the_picture()
    {
        // Full everywhere but around 0.6, 0.6, and at the bottom right where health is shown.
        var things = (from x in Enumerable.Range(0, 21) from y in Enumerable.Range(0, 21) select (X: x * 0.05f, Y: y * 0.05f))
            .Where(t => (MathF.Abs(t.X - 0.6f) > 0.09f || MathF.Abs(t.Y - 0.6f) > 0.14f) && (t.X < 0.8f || t.Y > 0.3f)).ToList();
        var spot = KnightBagRules.SpotInView(things, 1.78f);
        Assert.InRange(spot.X, 0.55f, 0.65f);
        Assert.InRange(spot.Y, 0.53f, 0.67f);
    }

    [Fact]
    public void It_never_gets_larger_or_tiny()
    {
        Assert.Equal(1f, KnightBagRules.Scale(0.1f, 1f));
        Assert.Equal(0.2f, KnightBagRules.Scale(9f, 1f));
        Assert.Equal(0.27f, KnightBagRules.Scale(1f, 1f), 3);
    }

    private static (float, float) Of((float X, float Y, float Room) spot) => (spot.X, spot.Y);
}
