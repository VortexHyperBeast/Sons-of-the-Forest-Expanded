using ExpandedCore;
using Xunit;

public class GoggleTests
{
    [Fact]
    public void The_edge_is_black_in_the_corners_and_clear_in_the_middle()
    {
        Assert.Equal(0f, GoggleRules.Edge(0.5f, 0.5f, 100));
        Assert.Equal(1f, GoggleRules.Edge(0f, 0f, 100));
        Assert.Equal(1f, GoggleRules.Edge(1f, 1f, 100));
        // Top and bottom stay open in the middle, where the player aims and reads.
        Assert.True(GoggleRules.Edge(0.5f, 0.98f, 100) < 0.05f);
        Assert.True(GoggleRules.Edge(0.05f, 0.5f, 100) < 0.7f);
    }

    [Fact]
    public void A_stronger_edge_leaves_less_and_none_leaves_all()
    {
        long Black(int percent) => GoggleRules.EdgePicture(percent).Sum(b => (long)b);
        Assert.Equal(0, Black(0));
        Assert.True(Black(50) < Black(100) && Black(100) < Black(150));
        // Most of the view stays free, also with the strongest edge.
        Assert.True(Black(100) < 255L * GoggleRules.EdgeWidth * GoggleRules.EdgeHeight * 0.25);
        Assert.True(Black(150) < 255L * GoggleRules.EdgeWidth * GoggleRules.EdgeHeight * 0.55);
    }

    [Fact]
    public void Both_sides_of_the_edge_are_the_same()
    {
        var picture = GoggleRules.EdgePicture(100);
        for (var y = 0; y < GoggleRules.EdgeHeight; y++)
        for (var x = 0; x < GoggleRules.EdgeWidth / 2; x++)
            Assert.InRange(picture[y * GoggleRules.EdgeWidth + x] - picture[y * GoggleRules.EdgeWidth + GoggleRules.EdgeWidth - 1 - x], -1, 1);
    }

    [Fact]
    public void Heat_fades_far_away_and_after_death()
    {
        var near = GoggleRules.Heat(Warmth.Enemy, 10f, -1f, 60);
        Assert.Equal(0.6f, near, 3);
        Assert.Equal(near, GoggleRules.Heat(Warmth.Enemy, 60f, -1f, 60));
        Assert.True(GoggleRules.Heat(Warmth.Enemy, 90f, -1f, 60) < near);
        Assert.Equal(0f, GoggleRules.Heat(Warmth.Enemy, 120f, -1f, 60));
        Assert.True(GoggleRules.Heat(Warmth.Enemy, 10f, 30f, 60) < near);
        Assert.Equal(0f, GoggleRules.Heat(Warmth.Enemy, 10f, 90f, 60));
        Assert.True(GoggleRules.Heat(Warmth.Friend, 10f, -1f, 60) < near);
    }

    [Fact]
    public void Brightness_does_not_make_the_warm_ones_glare()
    {
        foreach (var brightness in new[] { 0, 4, 10 })
        {
            var ev = GoggleRules.Exposure(brightness);
            var color = GoggleRules.Color(Warmth.Enemy, ev);
            Assert.Equal(1f, color.Red * MathF.Pow(2f, ev), 3);
        }
    }

    [Fact]
    public void Friends_and_enemies_look_different()
    {
        var enemy = GoggleRules.Color(Warmth.Enemy, 0f);
        var friend = GoggleRules.Color(Warmth.Friend, 0f);
        Assert.True(enemy.Red > enemy.Blue * 3 && friend.Blue > friend.Red * 3);
    }

    [Fact]
    public void Both_buttons_switch_once_until_they_are_let_go()
    {
        var both = new BothPressed();
        Assert.False(both.Look(true, false));
        Assert.True(both.Look(true, true));
        Assert.False(both.Look(true, true));
        Assert.False(both.Look(false, true));
        Assert.False(both.Look(true, true));
        Assert.False(both.Look(false, false));
        Assert.True(both.Look(true, true));
    }
}
