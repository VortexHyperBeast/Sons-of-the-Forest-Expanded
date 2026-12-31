using ExpandedTestConsole;
using Xunit;

public class PictureTests
{
    private static PictureLook Of((int, int, int) ground, (int, int, int) body) =>
        PictureLook.Of(200, 100, (x, y) => x is >= 90 and < 110 && y is >= 40 and < 60 ? body : ground);

    [Fact]
    public void Warm_colors_are_told_apart()
    {
        Assert.True(Of((40, 60, 55), (235, 140, 60)) is { Orange: 100, Blue: 0, Yellow: 0 });
        Assert.True(Of((40, 60, 55), (70, 150, 200)) is { Orange: 0, Blue: 100, Yellow: 0 });
        Assert.True(Of((40, 60, 55), (150, 140, 70)) is { Orange: 0, Blue: 0, Yellow: 100 });
    }

    [Fact]
    public void The_pictures_of_test_run420_fail()
    {
        // The colors measured there: snow, and the cannibal in front of it.
        var look = Of((0, 197, 125), (0, 178, 101));
        Assert.Equal(0, look.Orange + look.Blue + look.Yellow);
        Assert.True(look.WashedOut > 0.9f);
        Assert.Equal(0f, Of((40, 60, 55), (235, 140, 60)).WashedOut);
    }
}
