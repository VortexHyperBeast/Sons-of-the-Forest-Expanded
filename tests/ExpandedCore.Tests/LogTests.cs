using System.Numerics;
using Xunit;

namespace ExpandedCore.Tests;

public class LogTests
{
    private static readonly Vector3 Head = new(0f, 1.7f, 0f);

    [Theory]
    [InlineData(true, 0, 4)]
    [InlineData(true, 4, 4)]
    [InlineData(false, 0, 2)]
    [InlineData(false, 2, 2)]
    [InlineData(false, 3, 4)]
    [InlineData(false, 4, 4)]
    public void WhoCarriesMoreKeepsThemWhenItIsSwitchedOff(bool on, int carried, int room) => Assert.Equal(room, LogPile.Room(on, 2, carried));

    [Fact]
    public void NeverLessRoomThanInTheGame() => Assert.Equal(6, LogPile.Room(true, 6, 0));

    [Fact]
    public void SideBySideTheNewOnesGoOnTop()
    {
        var step = LogPile.Step(new Vector3(0.3f, 1.5f, 0f), new Vector3(0.6f, 1.5f, 0.2f), Vector3.UnitZ, Head);
        Assert.True(Vector3.Distance(step, new Vector3(0f, 0.3f, 0f)) < 0.001f, step.ToString());
    }

    [Theory]
    [InlineData(0.3f)]
    [InlineData(-0.3f)]
    public void OneAboveTheOtherTheNewOnesGoAwayFromTheHead(float side)
    {
        var step = LogPile.Step(new Vector3(side, 1.5f, 0f), new Vector3(side, 1.8f, 0f), Vector3.UnitZ, Head);
        Assert.True(Vector3.Distance(step, new Vector3(side, 0f, 0f)) < 0.001f, step.ToString());
    }

    [Fact]
    public void TheOrderOfTheTwoDoesNotMatter()
    {
        var (a, b) = (new Vector3(0.3f, 1.4f, 0f), new Vector3(0.5f, 1.6f, 0f));
        Assert.True(Vector3.Distance(LogPile.Step(a, b, Vector3.UnitZ, Head), LogPile.Step(b, a, -Vector3.UnitZ, Head)) < 0.001f);
    }

    [Theory]
    [InlineData(0f, 0f, 1f)]
    [InlineData(0f, 1f, 0f)]
    public void TwoInTheSamePlaceStillGiveAStep(float x, float y, float z)
    {
        var step = LogPile.Step(Head, Head, new Vector3(x, y, z), Head);
        Assert.True(step.Length() is > 0.2f and < 0.4f, step.ToString());
    }
}
