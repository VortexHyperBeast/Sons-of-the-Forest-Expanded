using Xunit;

namespace ExpandedCore.Tests;

public sealed class RiverTests
{
    private const float Frame = 1f / 60f;

    /// <summary>A log in water that slows it down, on a slope to +X.</summary>
    private static (float X, float Y, float Z) Drift(RiverRules rules, float seconds, float wanted, float drag, (float X, float Y, float Z) speed, bool blocked = false)
    {
        for (var time = 0f; time < seconds; time += Frame)
        {
            Assert.True(rules.Flow(0f, 0f, 0.02f, 0f, Frame));
            speed = rules.Steer(speed.X, speed.Y, speed.Z, wanted, drag, Frame) ?? speed;
            var kept = 1f - drag * Frame;
            speed = blocked ? (0f, 0f, 0f) : (speed.X * kept, speed.Y * kept, speed.Z * kept);
        }

        return speed;
    }

    [Theory]
    [InlineData(RiverSpeed.Fast, 0f)]
    [InlineData(RiverSpeed.Fast, 3f)]
    [InlineData(RiverSpeed.Faster, 1f)]
    public void A_log_soon_goes_as_fast_as_wanted_and_not_faster(RiverSpeed speed, float drag)
    {
        var wanted = RiverRules.Wanted(speed);
        Assert.InRange(Drift(new RiverRules(), 4f, wanted, drag, (0f, 0f, 0f)).X, wanted * 0.85f, wanted + 0.01f);
    }

    [Fact]
    public void Off_changes_nothing()
    {
        var rules = new RiverRules();
        rules.Flow(1f, 0f, 0f, 0f, Frame);
        Assert.Null(rules.Steer(1f, 5f, 0f, RiverRules.Wanted(RiverSpeed.Off), 0f, Frame));
    }

    [Fact]
    public void It_does_not_jump_out_of_the_river_and_stops_drifting_sideways()
    {
        var rules = new RiverRules();
        rules.Flow(0f, 0f, 0.02f, 0f, Frame);
        var first = rules.Steer(3f, 6f, 4f, 3f, 0f, Frame).Value;
        Assert.InRange(first.Y, 0f, 1f);
        Assert.InRange(Drift(rules, 3f, 3f, 0f, first).Z, 0f, 0.1f);
    }

    [Fact]
    public void Falling_is_left_alone()
    {
        var rules = new RiverRules();
        rules.Flow(0f, 0f, 0.02f, 0f, Frame);
        Assert.Equal(-7f, rules.Steer(3f, -7f, 0f, 3f, 0f, Frame).Value.Y);
    }

    [Fact]
    public void A_log_against_a_rock_is_left_alone_for_a_while_and_tried_again()
    {
        var rules = new RiverRules();
        Drift(rules, 3f, 3f, 0f, (0f, 0f, 0f), blocked: true);
        Assert.True(rules.Jammed);
        Assert.InRange(Drift(rules, 10f, 3f, 0f, (0f, 0f, 0f)).X, 2.5f, 3.01f);
    }

    [Fact]
    public void A_flat_piece_of_a_river_is_known_by_its_name()
    {
        Assert.True(RiverRules.IsRiver("_StreamAColliderDeep0028_"));
        Assert.False(RiverRules.IsRiver("_LakePZone_NavCut-163"));
        Assert.False(RiverRules.IsRiver(null));
        Assert.True(RiverRules.IsFlat(0f, 0.002f));
        Assert.True(RiverRules.IsFlat(float.NaN, 0f));
        Assert.False(RiverRules.IsFlat(0f, -0.02f));
        var rules = new RiverRules();
        for (var t = 0f; t < 20f; t += Frame)
            Assert.True(rules.Flow(0f, 1f, 0f, 0f, Frame));
        Assert.Equal(1f, rules.DirectionZ, 3);
    }

    [Fact]
    public void Still_water_has_no_direction_but_a_short_flat_piece_of_a_river_keeps_it()
    {
        Assert.False(new RiverRules().Flow(0f, 0f, 0f, 0f, Frame));
        var rules = new RiverRules();
        Assert.True(rules.Flow(0f, 0f, 0.02f, 0f, 0.1f));
        Assert.True(rules.Flow(0f, 0f, 0f, 0f, 1f));
        Assert.Equal(1f, rules.DirectionX, 3);
        Assert.False(rules.Flow(0f, 0f, 0f, 0f, 5f));
        Assert.False(rules.Flow(float.NaN, 0f, float.NaN, 0f, 1f));
    }

    [Fact]
    public void The_waters_own_movement_counts_more_than_its_slope()
    {
        var rules = new RiverRules();
        rules.Flow(0f, 2f, 0.02f, 0f, Frame);
        Assert.Equal((0f, 1f), (rules.DirectionX, rules.DirectionZ));
    }

    [Fact]
    public void A_log_on_the_ground_gets_loose_against_friction_and_is_lifted()
    {
        var rules = new RiverRules();
        var speed = (X: 0f, Y: 0f, Z: 0f);
        for (var time = 0f; time < 2f; time += Frame)
        {
            rules.Flow(0f, 0f, 0.02f, 0f, Frame);
            speed = rules.Steer(speed.X, 0f, speed.Z, 3f, 0f, Frame, 0.8f) ?? speed;
            Assert.InRange(speed.Y, 0.3f, 0.6f);
            speed.X = Math.Max(0f, speed.X - 6f * Frame); // Friction of wood on stones.
        }

        Assert.True(speed.X > 0.8f, $"{speed.X}");
    }

    [Theory]
    [InlineData(2f, 0.2f, 0.1f, 1f)] // Deep on the left: +Z when it goes to +X.
    [InlineData(0.1f, 0.2f, 2f, -1f)]
    [InlineData(2f, 1.5f, 0.1f, 0f)] // Deep enough straight on.
    [InlineData(-40f, -45f, -60f, 0f)] // In a cave.
    public void It_goes_around_shallow_water(float left, float ahead, float right, float side)
    {
        var rules = new RiverRules();
        var speed = (X: 3f, Y: 0f, Z: 0f);
        for (var time = 0f; time < 2f; time += Frame)
        {
            rules.Flow(0f, 0f, 0.02f, 0f, Frame);
            rules.Look(left, ahead, right, Frame);
            speed = rules.Steer(speed.X, 0f, speed.Z, 3f, 0f, Frame) ?? speed;
        }

        Assert.Equal(side, Math.Abs(speed.Z) < 0.1f ? 0f : Math.Sign(speed.Z));
        Assert.True(speed.X > 1f);
    }
}
