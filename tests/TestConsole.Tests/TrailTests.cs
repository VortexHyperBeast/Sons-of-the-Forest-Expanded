using ExpandedTestConsole;
using Xunit;

namespace TestConsole.Tests;

public sealed class TrailTests
{
    private const float Every = 0.25f;

    /// <summary>The player "me" stands at 0, "partner" at 100. The character is at the given metres, look by look.</summary>
    private static Trail Walk(Func<float, float> metres, float seconds, Func<float, string> action = null, Trail trail = null, float from = 0f)
    {
        trail ??= new Trail("Andy1", "me", "partner");
        for (var t = 0f; t <= seconds; t += Every)
        {
            var x = metres(t);
            trail.Add(new Sight(from + t, x, 0, 0, new[] { Math.Abs(x), Math.Abs(100 - x) }, "Combat", action?.Invoke(t) ?? "Idle", "me", 10, 20, 100, "-"));
        }

        return trail;
    }

    private static bool Good(Trail trail, string check, Trail other = null) => trail.Check(Expectation.Parse(check.Split(' ')), other).Good;

    [Fact]
    public void Attacks_are_counted_when_they_begin_and_only_since_the_mark()
    {
        string Action(float t) => t % 4 < 1 ? "Run To Attack" : "Watch Enemy";
        var trail = Walk(_ => 5, 11, Action);
        Assert.Equal((2, 11f), trail.Began("attack")); // He was attacking at the first look already: that one began before.
        trail.Mark();
        Walk(_ => 5, 8, _ => "Watch Enemy", trail, 11.25f);
        Assert.Equal(0, trail.Began("attack").Times);
    }

    [Fact]
    public void Running_away_is_away_from_one_and_closer_to_the_other()
    {
        var trail = Walk(t => 10 + 3 * t, 6);
        Assert.True(Good(trail, "away me for 5"));
        Assert.True(Good(trail, "away player for 5"));
        Assert.True(Good(trail, "closer partner for 5"));
        Assert.True(Good(trail, "away start for 5"));
        Assert.False(Good(trail, "closer me for 1"));
        Assert.False(Good(trail, "away me for 7"));
        Assert.True(Good(trail, "beyond 25 me"));
        Assert.False(Good(trail, "beyond 40 me"));
    }

    [Fact]
    public void Standing_circling_and_a_short_jump_are_no_way_away()
    {
        Assert.False(Good(Walk(_ => 10, 20), "away me for 3"));
        Assert.False(Good(Walk(t => 10 + MathF.Sin(t * 2), 20), "away me for 3"));
        // One fast second, then nothing: a jump must not count as five seconds of walking.
        Assert.False(Good(Walk(t => 10 + 4 * Math.Min(t, 1), 20), "away me for 5"));
        Assert.False(Good(Walk(t => t < 3 ? 10 + 3 * t : 19 - 3 * (t - 3), 6), "away me for 5"));
        Assert.True(Good(Walk(t => 10 + 3 * t + MathF.Sin(t * 5), 8), "away me for 5"));
    }

    [Fact]
    public void A_gap_is_not_time_that_was_seen()
    {
        var trail = Walk(t => 10 + 3 * t, 2);
        trail.Gone(2.5f, false);
        Walk(t => 40 + 3 * t, 2, null, trail, 10);
        Assert.False(Good(trail, "away me for 4"));
        Assert.False(Good(trail, "beyond 10 me for 5"));
        Assert.True(Good(trail, "away me for 2"));
    }

    [Fact]
    public void A_player_who_runs_or_is_put_away_is_no_flight_of_the_character()
    {
        var trail = new Trail("Andy1", "me");
        for (var t = 0f; t <= 8; t += Every)
            trail.Add(new Sight(t, 0, 0, 0, new[] { 5 + 5 * t }, "World", "Idle", "none", 0, 0, 100, "-"));
        Assert.False(Good(trail, "away me for 1"));
        // Put 40 m away in the middle, and walking towards the player before and after it.
        Assert.False(Good(Walk(t => t < 3 ? 20 - 2 * t : 60 - 2 * t, 6), "away me for 1"));
    }

    [Fact]
    public void Staying_near_and_the_mark()
    {
        var trail = Walk(t => 10 + 3 * t, 5);
        trail.Mark();
        Walk(t => 25 + MathF.Sin(t), 12, null, trail, 5.25f);
        Assert.True(Good(trail, "within 3 start for 10"));
        Assert.False(Good(trail, "within 3 start for 15"));
        Assert.False(Good(trail, "away me for 4"));
    }

    [Fact]
    public void Actions_come_in_order_and_are_found_by_a_part_of_their_name()
    {
        var trail = Walk(_ => 5, 6, t => t < 2 ? "Taunt" : t < 4 ? "FleeFromStimuli" : "Taunt");
        Assert.True(Good(trail, "did flee"));
        Assert.False(Good(trail, "did attack"));
        Assert.True(Good(trail, "state combat"));
        Assert.True(Good(trail, "goes me"));
        Assert.Contains("Taunt 2 s > FleeFromStimuli 2 s > Taunt 2 s", trail.Summary());
        Assert.Contains("\"Taunt\"", trail.Check(Expectation.Parse(new[] { "did", "attack" })).Why);
    }

    [Fact]
    public void Lines_come_on_a_change_and_now_and_then()
    {
        var trail = new Trail("Andy1", "me");
        Sight At(float time, string action = "Idle", float fear = 0) => new(time, 0, 0, 0, new[] { -1f }, "World", action, "none", fear, 0, 100, "-");
        Assert.Contains("first look", trail.Add(At(0)));
        Assert.Null(trail.Add(At(1)));
        Assert.Contains("action Idle -> Flee", trail.Add(At(2, "Flee")));
        Assert.Null(trail.Add(At(3, "Flee", 5)));
        Assert.Contains("fear 0 -> 11", trail.Add(At(4, "Flee", 11)));
        Assert.NotNull(trail.Add(At(9.5f, "Flee", 11)));
        Assert.Contains("me not here", trail.Summary());
        Assert.False(Good(trail, "away me for 1"));
        Assert.NotNull(trail.Gone(10, false));
        Assert.Null(trail.Gone(11, false));
        Assert.False(Good(trail, "alive"));
        Assert.NotNull(trail.Gone(12, true));
        Assert.Null(trail.Gone(13, true));
        Assert.True(Good(trail, "dead"));
    }

    [Fact]
    public void Two_characters_come_together()
    {
        var one = Walk(t => 3 * t, 6);
        var other = Walk(_ => 30, 6);
        Assert.True(Good(one, "closer Andy2 for 5", other));
        Assert.False(Good(one, "away Andy2 for 1", other));
    }

    [Fact]
    public void Checks_are_read_and_nonsense_is_refused()
    {
        var want = Expectation.Parse("within 10 start for 8 in 40".Split(' '));
        Assert.Equal((Expect.Within, "start", 10f, 8f, 40f), (want.Kind, want.Whom, want.Metres, want.Seconds, want.Wait));
        foreach (var bad in new[] { "", "3", "away", "within me", "did", "fly me", "dead now" })
            Assert.Throws<CommandFailed>(() => Expectation.Parse(bad.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
    }
}
