using Xunit;

namespace ExpandedCore.Tests;

public class PathWalkTests
{
    [Fact]
    public void He_goes_around_the_corner_and_stops_at_the_end()
    {
        var way = new PathWalk(new[] { (0f, 5f, 0f), (10f, 6f, 0f), (10f, 7f, 10f) });
        Assert.Equal((4f, 0f), way.Step(0f, 0f, 4f));
        Assert.Equal(6f, way.Height);
        Assert.Equal((10f, 2f), way.Step(4f, 0f, 8f));
        Assert.False(way.Over);
        Assert.Equal((10f, 10f), way.Step(10f, 2f, 50f));
        Assert.True(way.Over);
        Assert.Equal((10f, 10f), way.Step(10f, 10f, 1f));
    }

    [Fact]
    public void Without_corners_he_stays()
    {
        var way = new PathWalk(Array.Empty<(float, float, float)>());
        Assert.True(way.Over);
        Assert.Equal((1f, 2f), way.Step(1f, 2f, 3f));
    }

    [Fact]
    public void Whoever_does_not_step_is_pushed_and_nobody_jumps()
    {
        Assert.Equal(0.7f * 4f * 0.1f, PathWalk.Pace(0f, 4f, 0.1f), 4);
        Assert.Equal(0.4f, PathWalk.Pace(0.4f, 4f, 0.1f), 4);
        Assert.Equal(1.4f * 4f * 0.1f, PathWalk.Pace(3f, 4f, 0.1f), 4);
    }
}
