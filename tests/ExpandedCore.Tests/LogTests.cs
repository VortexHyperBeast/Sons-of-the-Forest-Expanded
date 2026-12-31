using System.Numerics;
using Xunit;

namespace ExpandedCore.Tests;

public class LogTests
{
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

    // Carrying two logs, measured in the game's own pose: x to the right, z forward, feet at 0.
    private static readonly Vector3 First = new(0.336f, 1.593f, 0.093f);
    private static readonly Vector3 Second = new(0.394f, 1.810f, 0.166f);
    private static readonly Vector3 Along = new(-0.054f, -0.304f, 0.951f);
    private static readonly Vector3 PoseHead = new(-0.014f, 1.72f, 0.10f);
    private const float Half = 0.754f;
    private const float Thick = 0.132f; // Half of it.

    private static (Vector3 Third, Vector3 Fourth) Placed(Vector3 first, Vector3 second, Vector3 along, Vector3 head)
    {
        var placed = LogPile.OnTop(first, second, along, head);
        Assert.NotNull(placed);
        return (placed.Value.Third.Middle, placed.Value.Fourth.Middle);
    }

    private static float Between(Vector3 a, Vector3 b) => LogPile.Clear(a, Along, 10f, b);

    [Fact]
    public void AllFourTouchAndNoneIsInAnother()
    {
        var (third, fourth) = Placed(First, Second, Along, PoseHead);
        var apart = Between(First, Second);
        Assert.Equal(apart, Between(Second, third), 0.002f);
        Assert.Equal(apart, Between(Second, fourth), 0.002f);
        Assert.Equal(apart, Between(third, fourth), 0.002f);
        Assert.True(Between(First, fourth) > apart && Between(First, third) > apart);
    }

    [Fact]
    public void NoneGoesThroughHeadHandsOrArms()
    {
        var (third, fourth) = Placed(First, Second, Along, PoseHead);
        // Head, right shoulder, elbow, wrist, middle of the hand, finger tips, left wrist, left finger tips, and how thick they are.
        var body = new (Vector3 At, float Thick)[]
        {
            (PoseHead, 0.11f), (new(0.182f, 1.518f, 0.034f), 0.06f), (new(0.364f, 1.344f, 0.011f), 0.05f), (new(0.445f, 1.515f, 0.225f), 0.04f),
            (new(0.453f, 1.598f, 0.248f), 0.03f), (new(0.375f, 1.660f, 0.257f), 0.02f), (new(0.164f, 1.479f, 0.329f), 0.04f), (new(0.267f, 1.628f, 0.373f), 0.02f),
        };
        foreach (var log in new[] { third, fourth })
        {
            foreach (var part in body)
                Assert.True(LogPile.Clear(log, Along, Half, part.At) > Thick + part.Thick, $"{log} {part.At}");
        }
    }

    [Fact]
    public void TheNewOnesStayOnTheOuterSideOfTheHead()
    {
        var (third, fourth) = Placed(First, Second, Along, PoseHead);
        Assert.True(third.X > Second.X && fourth.X > third.X);
        Assert.True(third.Y > Second.Y && fourth.Y < third.Y);
        // Seen by the player the third may not hide more to the left than the game's own two.
        Assert.True(third.X - Thick > First.X - Thick);
    }

    [Fact]
    public void OnTheLeftShoulderItIsMirrored()
    {
        static Vector3 Mirror(Vector3 v) => v with { X = -v.X };
        var (third, fourth) = Placed(First, Second, Along, PoseHead);
        var (left3, left4) = Placed(Mirror(First), Mirror(Second), Mirror(Along), Mirror(PoseHead));
        Assert.True(Vector3.Distance(Mirror(third), left3) < 0.001f && Vector3.Distance(Mirror(fourth), left4) < 0.001f);
    }

    [Fact]
    public void TheOrderOfTheTwoDoesNotMatter()
    {
        var (third, fourth) = Placed(First, Second, Along, PoseHead);
        var (other3, other4) = Placed(Second, First, Along, PoseHead);
        Assert.True(Vector3.Distance(third, other3) < 0.001f && Vector3.Distance(fourth, other4) < 0.001f);
    }

    [Theory]
    [InlineData(-20f)]
    [InlineData(20f)]
    public void WalkingAndTurningKeepsThemInTheSamePlace(float degrees)
    {
        var turn = Quaternion.CreateFromYawPitchRoll(2f, 0f, degrees * MathF.PI / 180f);
        var (third, fourth) = Placed(First, Second, Along, PoseHead);
        Vector3 T(Vector3 v) => Vector3.Transform(v, turn);
        var (other3, other4) = Placed(T(First), T(Second), T(Along), T(PoseHead));
        Assert.True(Vector3.Distance(T(third), other3) < 0.001f && Vector3.Distance(T(fourth), other4) < 0.001f);
    }

    [Fact]
    public void NotWhileTheArmsAreMoving()
    {
        Assert.Null(LogPile.OnTop(First, First + new Vector3(0.24f, 0.02f, 0f), Along, PoseHead)); // Side by side.
        Assert.Null(LogPile.OnTop(First, First, Along, PoseHead));
        Assert.Null(LogPile.OnTop(First - Vector3.UnitY, Second - Vector3.UnitY, Along, PoseHead)); // At the hips.
        Assert.Null(LogPile.OnTop(First + Vector3.UnitX, Second + Vector3.UnitX, Along, PoseHead));
    }

    [Fact]
    public void ClearStopsAtTheEndOfTheLog()
    {
        Assert.Equal(1f, LogPile.Clear(Vector3.Zero, Vector3.UnitZ, 0.75f, new Vector3(0f, 0f, 1.75f)), 0.001f);
        Assert.Equal(0.5f, LogPile.Clear(Vector3.Zero, -Vector3.UnitZ, 0.75f, new Vector3(0.5f, 0f, 0.3f)), 0.001f);
    }
}
