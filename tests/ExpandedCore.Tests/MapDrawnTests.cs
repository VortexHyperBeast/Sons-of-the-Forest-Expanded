using System.Numerics;
using Xunit;

namespace ExpandedCore.Tests;

public class MapDrawnTests
{
    [Fact]
    public void Only_changes_are_written()
    {
        var written = new Written();
        Assert.True(written.Changes(0f));
        Assert.False(written.Changes(0f));
        Assert.True(written.Changes(0f, 0f, 1f));
        written.Forget();
        Assert.True(written.Changes(0f, 0f, 1f));
    }

    [Fact]
    public void Small_steps_add_up()
    {
        var written = new Written();
        written.Changes(0f, tolerance: 0.05f);
        var writes = 0;
        for (var i = 1; i <= 100; i++)
            writes += written.Changes(i * 0.02f, tolerance: 0.05f) ? 1 : 0;
        Assert.InRange(writes, 30, 35);
    }

    [Fact]
    public void An_area_lies_around_its_middle()
    {
        var area = new Area(10f, 20f, 4f, 6f);
        Assert.True(area.Contains(8f, 17f));
        Assert.True(area.Contains(11.9f, 22.9f));
        Assert.False(area.Contains(12f, 20f));
        Assert.False(area.Contains(10f, 16.9f));
    }

    [Fact]
    public void A_line_is_in_sight_when_a_part_of_it_is()
    {
        var view = new MapView(1000f, 1000f, 4000f, 4000f);
        view.Look(0f, 0f, 4f); // 500 m to each side.
        var across = Reach.Of(Mark.Line(new[] { (-900, 0), (900, 10) }, 1));
        Assert.Equal(new Reach(-900f, 0f, 900f, 10f), across);
        Assert.True(view.Sees(across, 0f));
        var far = Reach.Of(Mark.Symbol(700, 0, 0, 1));
        Assert.False(view.Sees(far, 100f));
        Assert.True(view.Sees(far, 250f));
    }

    [Fact]
    public void Things_stand_like_the_screen()
    {
        var hand = Quaternion.CreateFromYawPitchRoll(0.4f, -0.7f, 0.2f);
        var map = hand * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 1.1f);
        var turn = Upright.Between(map, hand);
        Assert.Equal(0f, Upright.Angle(map * turn, hand), 0.1f);
        // The hand may move as it likes, only the turning of the map counts.
        Assert.Equal(0f, Upright.Angle(turn, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -1.1f)), 0.1f);
        Assert.Equal(1.1f * 180f / MathF.PI, Upright.Angle(turn, Quaternion.Identity), 0.1f);
    }
}
