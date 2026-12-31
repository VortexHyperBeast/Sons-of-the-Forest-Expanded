using System.Numerics;
using Xunit;

namespace ExpandedCore.Tests;

public sealed class AkTests
{
    private static AkShape Shape()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Ak", "ak.bin"));
        return AkShape.Read(file);
    }

    [Fact]
    public void Half_way_between_two_far_rotations_all_four_numbers_go_the_same_way()
    {
        var (from, to) = (new AkPose(), new AkPose());
        (from.Values[3], from.Values[6]) = (0.8f, 0.6f);
        (to.Values[3], to.Values[6]) = (0.61f, -0.8f);
        from.Mix(to, 0.5f);
        Assert.Equal(0.705f, from.Values[3], 3);
        Assert.Equal(-0.1f, from.Values[6], 3);
    }

    [Fact]
    public void The_file_has_all_parts_and_animations()
    {
        var shape = Shape();
        Assert.Equal(5, shape.Parts.Length);
        foreach (var part in shape.Parts)
        {
            Assert.True(part.Count > 50);
            Assert.All(part.Triangles, t => Assert.InRange(t, 0, part.Count - 1));
            Assert.Equal(part.Count * 2, part.Uv.Length);
            Assert.Equal(part.Points.Length, part.Normals.Length);
        }

        foreach (var name in new[] { AkRules.Hold, AkRules.Shot, AkRules.Tactical, AkRules.TacticalOther, AkRules.Empty })
            Assert.True(shape.Clips.ContainsKey(name), name);
        foreach (var name in new[] { AkRules.Tactical, AkRules.TacticalOther, AkRules.Empty })
        {
            var (taken, sits, bolt) = AkRules.Times(name);
            Assert.True(0f < taken && taken < sits && sits < shape.Clips[name].Length && bolt < shape.Clips[name].Length);
        }
    }

    [Fact]
    public void Animations_move_smoothly_and_end_where_the_rifle_is_held()
    {
        var shape = Shape();
        var hold = new AkPose();
        shape.Clips[AkRules.Hold].Sample(0f, hold);
        foreach (var clip in shape.Clips.Values)
        {
            var (before, now) = (new AkPose(), new AkPose());
            clip.Sample(0f, before);
            for (var time = 1f / 120f; time < clip.Length; time += 1f / 120f)
            {
                clip.Sample(time, now);
                Assert.All(now.Values, v => Assert.True(float.IsFinite(v)));
                Assert.InRange(Vector3.Distance(now.Knuckle(0), before.Knuckle(0)), 0f, 0.08f);
                Assert.InRange(now.Turn(0).Length(), 0.95f, 1.05f);
                clip.Sample(time, before);
            }

            Assert.InRange(Vector3.Distance(now.Knuckle(0), hold.Knuckle(0)), 0f, 0.06f);
            Assert.InRange(Vector3.Distance(now.Knuckle(1), hold.Knuckle(1)), 0f, 0.06f);
        }
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    public void The_rate_of_fire_does_not_depend_on_the_frame_rate(int frames)
    {
        var trigger = new AkTrigger();
        trigger.Update(0f, false, true);
        var shots = 0;
        for (var i = 1; i <= frames * 2; i++)
            shots += trigger.Update(i / (float)frames, true, true) ? 1 : 0;
        Assert.InRange(shots, 21, 23); // 650 per minute for two seconds.
    }

    [Fact]
    public void Whoever_holds_the_button_already_has_to_press_again()
    {
        var trigger = new AkTrigger();
        Assert.False(trigger.Update(1f, true, true));
        Assert.False(trigger.Update(1.1f, false, true));
        Assert.True(trigger.Update(1.2f, true, true));
        trigger.LetGoFirst();
        Assert.False(trigger.Update(2f, true, true));
        trigger.Update(2.1f, false, true);
        Assert.False(trigger.Update(2.2f, true, false));
    }

    [Fact]
    public void It_is_exact_but_no_laser()
    {
        Assert.InRange(AkRules.Spread(true, false, 0f), 0.05f, 0.2f);
        Assert.True(AkRules.Spread(true, false, 1f) > AkRules.Spread(true, false, 0f) * 3f);
        Assert.True(AkRules.Spread(false, false, 0f) > AkRules.Spread(true, false, 1f));
        Assert.True(AkRules.Spread(true, true, 0f) > AkRules.Spread(true, false, 0f));
        var trigger = new AkTrigger();
        trigger.Update(0f, false, true);
        for (var now = 0.01f; now < 2f; now += 0.01f)
            trigger.Update(now, true, true);
        Assert.True(trigger.Heat(2f) > 0.5f);
        Assert.Equal(0f, trigger.Heat(3.5f));
    }

    [Fact]
    public void The_view_goes_up_and_comes_back_a_part_of_the_way()
    {
        var recoil = new AkRecoil();
        recoil.Kick(1f, 0.2f);
        var (up, highest) = (0f, 0f);
        for (var i = 0; i < 300; i++)
        {
            up += recoil.Step(1f / 60f).Up;
            highest = Math.Max(highest, up);
        }

        Assert.InRange(highest, 0.8f, 1f);
        Assert.InRange(up, 0.55f, 0.65f);
        Assert.False(recoil.IsBusy);
    }

    [Fact]
    public void Others_hear_of_a_reload_and_nonsense_is_dropped()
    {
        var text = AkList.Pack(new[] { (7UL, "reload:2"), (3UL, "reloadEmpty:11"), (4UL, "dance:1"), (5UL, "") });
        var all = AkList.Unpack(text);
        Assert.Equal(2, all.Count);
        Assert.Equal("reload:2", all[7]);
        Assert.Equal("reloadEmpty:11", all[3]);
        Assert.Empty(AkList.Unpack("x:reload:1;5:reload;5:reload:-1;;:"));
        Assert.Empty(AkList.Unpack(null));
        Assert.Equal(AkRules.Empty, AkRules.ReloadFor(0, true));
        Assert.Equal(AkRules.Tactical, AkRules.ReloadFor(5, false));
    }

    [Fact]
    public void Everybody_finds_one_and_the_world_remembers_it()
    {
        var finds = new AkFinds();
        Assert.False(finds.Find(0f, 0f, 0f));
        Assert.True(finds.Find(1150f, 40.5f, -600f));
        Assert.False(finds.Find(1160f, 40f, -600f));
        Assert.True(finds.Take("host"));
        Assert.False(finds.Take("host"));
        Assert.True(finds.Take("0A1B2C3D4E5F"));
        Assert.False(finds.Take("a|b,c"));
        var other = new AkFinds();
        other.Read(finds.Write());
        Assert.Equal((1150f, 40.5f, -600f), other.Spot);
        Assert.Equal(2, other.Count);
        Assert.False(other.Take("host"));
        foreach (var bad in new[] { null, "", "|", "nan 1 2|", "1e30 0 0|host", "1 2|x|y" })
        {
            other.Read(bad);
            Assert.Null(other.Spot);
        }
    }
}
