using ExpandedMenus;
using Xunit;

public class TurningTests
{
    private const float Frame = 1 / 60f;

    private static float Run(Turning turn, float from, float seconds, Action each = null)
    {
        for (var t = 0f; t < seconds; t += Frame)
        {
            each?.Invoke();
            turn.Update(from + t, Frame);
        }

        return turn.Yaw;
    }

    [Fact]
    public void AloneHeSwaysALittle()
    {
        var turn = new Turning();
        float least = 999, most = -999;
        Run(turn, 0, 30, () => (least, most) = (Math.Min(least, turn.Yaw), Math.Max(most, turn.Yaw)));
        Assert.InRange(least, -8.1f, -7);
        Assert.InRange(most, 35, 36.1f);
    }

    [Fact]
    public void HisFrontFollowsTheHand()
    {
        var (left, right) = (new Turning(), new Turning());
        left.Drag(-0.2f);
        right.Stick(1, 0.1f);
        Assert.Equal(Turning.Middle + 60, Run(left, 0, 1), 1);
        Assert.Equal(Turning.Middle - 17, Run(right, 0, 1), 1);
    }

    [Fact]
    public void HeStaysAsLongAsHeIsHeldAndThenTurnsBack()
    {
        var turn = new Turning();
        turn.By(150);
        Assert.Equal(Turning.Middle + 150, Run(turn, 0, 20, turn.Hold), 1);
        Assert.Equal(Turning.Middle + 150, Run(turn, 20, Turning.Patience - 0.5f), 1);
        Assert.InRange(Run(turn, 30, 6), -9, 37);
    }

    [Fact]
    public void AllTheWayRoundNeverJumpsOnTheWayBack()
    {
        var turn = new Turning();
        for (var i = 0; i < 100; i++)
            turn.Drag(0.1f);
        Assert.InRange(turn.Yaw, -180, 180);
        turn.Update(0, Frame);
        var was = turn.Yaw;
        Run(turn, 0, 12, () =>
        {
            var step = Math.Abs(turn.Yaw - was) % 360;
            Assert.True(Math.Min(step, 360 - step) < 6);
            was = turn.Yaw;
        });
    }

    [Fact]
    public void ALooseStickAndNonsenseDoNothing()
    {
        var turn = new Turning();
        turn.Stick(0.15f, 0.1f);
        turn.By(float.NaN);
        turn.Update(0, Frame);
        Assert.Equal(Turning.Middle, turn.Yaw, 2);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(36, -16.2f)]
    [InlineData(-8, 3.6f)]
    [InlineData(180, 0)]
    [InlineData(-180, 0)]
    public void TheHeadLooksAtThePlayerButNeverOverItsBack(float yaw, float head) => Assert.Equal(head, Turning.Head(yaw), 1);
}
