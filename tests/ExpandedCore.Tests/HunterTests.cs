using ExpandedCore;
using Xunit;

public sealed class HunterTests
{
    [Fact]
    public void Searchers_look_at_the_last_place_and_begin_apart()
    {
        var firsts = Enumerable.Range(0, 3).Select(i => HunterRules.Points(100f, 50f, 0f, 2f, i)).ToList();
        Assert.All(firsts, p => Assert.Contains((100f, 50f), p));
        Assert.Equal(3, firsts.Select(p => p[0]).Distinct().Count());
        Assert.Equal((100f, 68f), firsts[1][0]);
        Assert.All(HunterRules.Points(0f, 0f, 0f, 0f, 1), p => Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Z)));
        Assert.Equal(0, HunterRules.Searchers(Cunning.Off));
    }

    [Fact]
    public void Cover_is_on_the_far_side_of_the_tree()
    {
        var (x, z) = HunterRules.Behind(10f, 0f, 0f, 0f);
        Assert.InRange(x, 11f, 11.5f);
        Assert.Equal(0f, z, 3);
    }

    [Fact]
    public void A_way_around_goes_to_the_side_and_a_little_on()
    {
        var left = HunterRules.Around(0f, 0f, 0f, 20f, true);
        var right = HunterRules.Around(0f, 0f, 0f, 20f, false);
        Assert.True(left.X < -6f && left.Z > 1f);
        Assert.True(right.X > 6f && right.Z > 1f);
    }

    [Fact]
    public void A_tribe_expects_what_it_saw_often_and_forgets_it()
    {
        var book = new HabitBook();
        book.Saw(1, Habit.FromAfar, 0f);
        book.Saw(1, Habit.FromAfar, 1f);
        Assert.Equal(Habit.None, book.Expects(1, 1f));
        book.Saw(1, Habit.FromAfar, 2f);
        Assert.Equal(Habit.FromAfar, book.Expects(1, 2f));
        Assert.Equal(Habit.None, book.Expects(2, 2f));
        Assert.Equal(Habit.FromAfar, HabitBook.Read(book.ToString()).Expects(1, 2f));
        Assert.Equal(Habit.None, book.Expects(1, 200f));
        for (var i = 0; i < 4; i++)
            book.Saw(1, Habit.UpClose, 3f);
        Assert.Equal(Habit.UpClose, book.Expects(1, 3f));
        Assert.Equal(Habit.None, HabitBook.Read("a,b|1,2,3,4|1,NaN,1,1,1").Expects(1, 0f));
    }

    [Fact]
    public void Somebody_who_wants_on_but_does_not_move_is_stuck_once()
    {
        var way = new Headway();
        Assert.False(way.IsStuck(0f, 0f, true, 0f));
        Assert.False(way.IsStuck(0.2f, 0f, true, 3f));
        Assert.True(way.IsStuck(0.3f, 0f, true, 4.1f));
        Assert.False(way.IsStuck(0.3f, 0f, true, 10f));
        Assert.False(way.IsStuck(0.3f, 0f, true, 25f));
        Assert.True(way.IsStuck(0.3f, 0f, true, 29.5f));
    }

    [Fact]
    public void Walking_or_waiting_is_not_stuck()
    {
        var way = new Headway();
        for (var i = 0; i < 100; i++)
            Assert.False(way.IsStuck(i * 0.3f, 0f, true, i * 0.5f));
        way = new Headway();
        for (var i = 0; i < 100; i++)
            Assert.False(way.IsStuck(0f, 0f, i % 6 != 0, i * 0.5f));
    }

    [Fact]
    public void There_is_time_to_get_to_every_stop()
    {
        var round = ScoutRules.Round(0f, 0f, 0f, 60f, false);
        var leg = Tactics.Distance(round[0].X, round[0].Z, round[1].X, round[1].Z);
        // 14 s in the round of test-run420 were just enough for a straight line.
        Assert.True(HunterRules.TimeFor(leg, 3f) > 1.5f * leg / 3f);
        Assert.True(round.Count * (HunterRules.TimeFor(leg, 3f) + ScoutRules.StopsFor) < ScoutRules.Longest);
        // Three places from the edge of the area, with looking around.
        Assert.True((45f + 18f + 18f) / 3.5f * 1.2f + 3f * HunterRules.LooksFor < HunterRules.SearchesFor);
    }

    [Fact]
    public void A_scout_walks_around_the_base()
    {
        var round = ScoutRules.Round(100f, 100f, 100f, 170f, true);
        Assert.Equal(ScoutRules.Stops, round.Count);
        Assert.All(round, p => Assert.Equal(ScoutRules.Ring, Tactics.Distance(p.X, p.Z, 100f, 100f), 2));
        Assert.Equal((100f, 140f), (MathF.Round(round[0].X, 2), MathF.Round(round[0].Z, 2)));
        Assert.True(ScoutRules.Wait(Habit.Traps) < ScoutRules.Wait(Habit.None));
    }

    [Fact]
    public void The_weakest_wall_is_a_door_or_a_broken_one()
    {
        Assert.True(ScoutRules.Weakness("DoorStructure", 1f) > ScoutRules.Weakness("WallStructure", 1f));
        Assert.True(ScoutRules.Weakness("WallStructure", 0.2f) > ScoutRules.Weakness("DoorStructure", 1f));
        Assert.True(ScoutRules.Weakness("RockWallStructure", 1f) > 0f);
        Assert.Equal(0f, ScoutRules.Weakness("FloorStructure", 0f));
    }

    [Fact]
    public void What_a_scout_saw_is_forgotten()
    {
        var book = new ScoutBook { NextAt = 50f };
        book.Learn(3, 1f, 2f, 3f, 10f);
        var read = ScoutBook.Read(book.ToString());
        Assert.True(read.Knows(3, 20f));
        Assert.False(read.Knows(2, 20f));
        Assert.False(read.Knows(3, 90f));
        Assert.Equal((50f, 1f, 2f, 3f), (read.NextAt, read.X, read.Y, read.Z));
        Assert.False(ScoutBook.Read("x;1;2;3;4;5").Knows(1, 0f));
        Assert.False(ScoutBook.Read(null).Knows(-1, 0f));
    }
}
