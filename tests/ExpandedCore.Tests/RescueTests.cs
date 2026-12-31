using Xunit;

namespace ExpandedCore.Tests;

public sealed class RescueTests
{
    private const float Every = 2f;
    private readonly StuckWatch _watch = new();
    private float _now = 100f;

    /// <summary>Looks until a step is due, at most for this many seconds.</summary>
    private RescueStep Run(float seconds, Func<float, Look> look, bool known = false)
    {
        for (var end = _now + seconds; _now < end;)
        {
            _now += Every;
            var step = _watch.Next(_now, look(_now), known);
            if (step != RescueStep.None || _watch.Ended != null)
                return step;
        }

        return RescueStep.None;
    }

    private static Look At(float x, float y = 0, float z = 0, bool busy = false, bool wants = true, Trap trap = Trap.None, float goal = 50) =>
        new(x, y, z, busy, wants, trap, goal);

    [Fact]
    public void Standing_still_with_a_goal_goes_through_all_steps()
    {
        var began = _now;
        Assert.Equal(RescueStep.Nudge, Run(60, _ => At(1)));
        Assert.InRange(_now - began, StuckWatch.StillAfter, StuckWatch.StillAfter + 3 * Every);
        _watch.Took(RescueStep.Nudge, _now, 1, 0, 0);
        Assert.Equal(RescueStep.None, Run(StuckWatch.NextStepAfter - Every, _ => At(1)));
        Assert.Equal(RescueStep.Hop, Run(2 * Every, _ => At(1)));
        _watch.Took(RescueStep.Hop, _now, 5, 0, 0);
        Assert.Equal(RescueStep.Teleport, Run(20, _ => At(5)));
        _watch.Took(RescueStep.Teleport, _now, 40, 0, 0);
        var x = 40f;
        Assert.Equal(RescueStep.None, Run(20, _ => At(x += 3)));
        Assert.True(_watch.Worked);
        Assert.Contains("teleport", _watch.Ended);
        Assert.False(_watch.Rescuing);
    }

    [Fact]
    public void A_step_that_was_not_taken_yet_stays_due()
    {
        Run(60, _ => At(1));
        _now += Every;
        Assert.Equal(RescueStep.Nudge, _watch.Next(_now, At(1)));
    }

    [Fact]
    public void Walking_resting_fighting_and_sleeping_are_left_alone()
    {
        var x = 0f;
        Assert.Equal(RescueStep.None, Run(300, _ => At(x += 2)));
        Assert.Equal(RescueStep.None, Run(300, _ => At(x, wants: false)));
        Assert.Equal(RescueStep.None, Run(300, _ => At(x, busy: true)));
        Assert.Null(_watch.Ended);
    }

    [Fact]
    public void Working_with_short_walks_is_left_alone()
    {
        // Chops for 12 s, walks 6 m, and so on.
        Assert.Equal(RescueStep.None, Run(600, t => At((int)(t / 14) * 6f, wants: t % 14 < 2, goal: 5)));
    }

    [Fact]
    public void Paths_that_fail_now_and_then_count_as_wanting_to_walk()
    {
        Assert.Equal(RescueStep.Nudge, Run(60, t => At(0, wants: t % 6 < 2)));
    }

    [Fact]
    public void Tries_with_long_breaks_in_between_add_up()
    {
        Assert.Equal(RescueStep.Nudge, Run(150, t => At(0, wants: t % 30 < 2)));
    }

    [Fact]
    public void One_try_and_then_a_long_rest_is_left_alone()
    {
        Assert.Equal(RescueStep.None, Run(1200, t => At(0, wants: t % 120 < 2)));
        Assert.Contains("leaves it alone", _watch.Explain(_now));
    }

    [Fact]
    public void Resting_after_a_teleport_and_then_walking_on_needs_no_second_one()
    {
        // Seen in the game: Virginia rested at her goal for 15 s, then set off, and was teleported again at once.
        for (var step = RescueStep.Nudge; step <= RescueStep.Teleport; step++)
        {
            Assert.Equal(step, Run(60, _ => At(0)));
            _watch.Took(step, _now, 0, 0, 0);
        }

        var began = _now;
        Assert.Equal(RescueStep.None, Run(40, t => At(MathF.Max(0f, (t - began - 16f) * 2f), wants: t - began > 14f)));
        Assert.True(_watch.Worked);
    }

    [Fact]
    public void Walking_around_in_a_pen_is_noticed_when_the_goal_is_far()
    {
        Assert.Equal(RescueStep.Nudge, Run(120, t => At(t % 4 < 2 ? 0 : 6)));
        _watch.Reset();
        Assert.Equal(RescueStep.None, Run(120, t => At(t % 4 < 2 ? 0 : 6, goal: 8)));
    }

    [Fact]
    public void A_goal_that_is_unknown_for_a_moment_does_not_end_the_pen()
    {
        Assert.Equal(RescueStep.Nudge, Run(200, t => At(t % 4 < 2 ? 0 : 6, wants: t % 20 < 14, goal: t % 20 < 14 ? 50 : -1)));
    }

    [Fact]
    public void Walking_on_in_the_same_pen_is_no_success()
    {
        var steps = new List<RescueStep>();
        for (var i = 0; i < 3; i++)
        {
            steps.Add(Run(120, t => At(t % 4 < 2 ? 0 : 9)));
            Assert.Null(_watch.Ended);
            _watch.Took(steps[^1], _now, 0, 0, 0);
        }

        Assert.Equal(new[] { RescueStep.Nudge, RescueStep.Hop, RescueStep.Teleport }, steps);
        var x = 0f;
        Assert.Equal(RescueStep.None, Run(20, _ => At(x += 3)));
        Assert.True(_watch.Worked);
    }

    [Fact]
    public void Caught_in_water_skips_the_nudge_and_swimming_on_is_a_success()
    {
        Assert.Equal(RescueStep.Hop, Run(60, _ => At(0, trap: Trap.Water)));
        _watch.Took(RescueStep.Hop, _now, 0, 0, 0);
        var x = 0f;
        Assert.Equal(RescueStep.None, Run(20, _ => At(x += 3, trap: Trap.Water)));
        Assert.True(_watch.Worked);
    }

    [Fact]
    public void Without_a_place_it_searches_again_and_does_not_give_up()
    {
        Assert.Equal(RescueStep.Hop, Run(60, _ => At(0, trap: Trap.Water)));
        for (var i = 0; i < 10; i++)
        {
            _watch.NoPlace(_now);
            var since = _now;
            Assert.Equal(RescueStep.Teleport, Run(60, _ => At(0, trap: Trap.Water)));
            Assert.InRange(_now - since, 30, 30 + 2 * Every);
        }

        _watch.Took(RescueStep.Teleport, _now, 0, 0, 0);
        Assert.Equal(RescueStep.Teleport, Run(StuckWatch.NextStepAfter + Every, _ => At(0, trap: Trap.Water)));
    }

    [Fact]
    public void Without_a_place_far_from_the_middle_of_the_map_he_does_not_count_as_free()
    {
        Assert.Equal(RescueStep.Hop, Run(60, _ => At(500, trap: Trap.Water)));
        _watch.NoPlace(_now);
        var since = _now;
        Assert.Equal(RescueStep.Teleport, Run(60, _ => At(500, trap: Trap.Water)));
        Assert.False(_watch.Worked);
        Assert.InRange(_now - since, 30, 30 + 2 * Every);
    }

    [Theory]
    [InlineData(1u, 1u, 2u, 1u)] // He can walk there: this ground.
    [InlineData(1u, 3u, 1u, 1u)] // The goal is on a rock, he stands where the players are.
    [InlineData(3u, 1u, 1u, 1u)] // He is on the rock.
    [InlineData(3u, 1u, 2u, 1u)]
    [InlineData(3u, null, 1u, 1u)] // No goal: to the players.
    [InlineData(3u, null, null, 3u)]
    [InlineData(null, null, null, null)]
    public void The_way_out_leads_to_open_ground(uint? own, uint? goal, uint? player, uint? expected) =>
        Assert.Equal(expected, WayOut.Ground(own, goal, player));

    [Fact]
    public void A_goal_without_a_way_to_the_players_is_closed()
    {
        Assert.True(WayOut.Closed(3, 1));
        Assert.False(WayOut.Closed(1, 1));
        Assert.False(WayOut.Closed(3, null));
        Assert.False(WayOut.Closed(null, 1));
    }

    [Fact]
    public void Under_the_map_is_quick_and_skips_the_nudge()
    {
        var began = _now;
        Assert.Equal(RescueStep.Hop, Run(60, t => At(0, -t, wants: false, trap: Trap.UnderMap)));
        Assert.InRange(_now - began, StuckWatch.UnderMapAfter, 10);
        _watch.Took(RescueStep.Hop, _now, 0, 0, 0);
        Assert.Equal(RescueStep.None, Run(60, _ => At(0, wants: false)));
        Assert.True(_watch.Worked);
    }

    [Fact]
    public void A_known_spot_skips_the_nudge()
    {
        Assert.Equal(RescueStep.Hop, Run(60, _ => At(0), known: true));
    }

    [Fact]
    public void It_gives_up_for_a_while_and_then_tries_again()
    {
        Look Stuck(float _) => At(0);
        var step = Run(60, Stuck);
        var teleports = 0;
        while (step != RescueStep.None)
        {
            teleports += step == RescueStep.Teleport ? 1 : 0;
            _watch.Took(step, _now, 0, 0, 0);
            step = Run(60, Stuck);
        }

        Assert.Equal(StuckWatch.MostTeleports, teleports);
        Assert.False(_watch.Worked);
        Assert.Contains("still stuck", _watch.Ended);
        Assert.Equal(RescueStep.None, Run(StuckWatch.GiveUpFor - 10, Stuck));
        Assert.Equal(RescueStep.Nudge, Run(20, Stuck));
    }

    [Fact]
    public void After_a_long_gap_it_starts_from_zero()
    {
        Run(18, _ => At(0));
        _now += 100;
        Assert.Equal(RescueStep.None, Run(16, _ => At(0)));
    }

    [Fact]
    public void Bad_spots_are_counted_kept_and_limited()
    {
        var spots = new BadSpots();
        Assert.Equal(1, spots.Add(10.55f, 2, -3));
        Assert.True(spots.Near(12, 2, -3));
        Assert.False(spots.Known(10, 2, -3));
        Assert.Equal(2, spots.Add(11, 2, -3));
        var again = BadSpots.Parse(spots.ToString());
        Assert.True(again.Known(10, 2, -3));
        Assert.False(again.Near(20, 2, -3));
        for (var i = 1; i < 100; i++)
            again.Add(i * 100, 0, 0);
        Assert.Equal(BadSpots.Most, again.Count);
        Assert.True(again.Known(10, 2, -3));
        Assert.Equal(0, BadSpots.Parse("x y z 1;1 2 3;NaN 1 1 1;1 1 1 -2").Count);
        Assert.Equal(0, BadSpots.Parse(null).Count);
    }
}
