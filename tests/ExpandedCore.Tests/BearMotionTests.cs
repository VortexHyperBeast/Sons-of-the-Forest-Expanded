using System.Numerics;
using ExpandedCore;
using Xunit;

public class BearMotionTests
{
    private const float Frame = 1f / 60f;

    private static (BearMotion Motion, Vector3[] Joints) Make(Func<float, float, float> ground = null)
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "bear.bin"));
        var shape = BearShape.Read(file);
        Assert.Equal(BearMotion.Names, shape.Bones);
        Vector3[] Of(float[] all) => Enumerable.Range(0, all.Length / 3).Select(i => new Vector3(all[i * 3], all[i * 3 + 1], all[i * 3 + 2])).ToArray();
        var rest = Of(shape.Joints);
        return (new BearMotion(rest, Of(shape.Toes), ground ?? ((_, _) => 0f)), rest);
    }

    /// <summary>Walks ahead with this speed in metres per second and looks at every frame.</summary>
    private static void Walk(BearMotion motion, float speed, float turn, float seconds, Action look, Func<float, BearFrame, BearFrame> change = null)
    {
        var (place, yaw) = (Vector3.Zero, 0f);
        for (var t = 0f; t < seconds; t += Frame)
        {
            yaw += turn * Frame;
            place += new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)) * Math.Min(speed, t * 5f) / BearRules.Scale * Frame;
            var frame = new BearFrame { Place = place, Yaw = yaw, Side = 1 };
            motion.Step(change?.Invoke(t, frame) ?? frame, Frame);
            look();
        }
    }

    [Theory]
    [InlineData(1.2f, 0f)]
    [InlineData(1.2f, 0.8f)]
    [InlineData(2.6f, 0f)]
    [InlineData(8f, 0f)]
    [InlineData(5f, -0.6f)]
    public void A_foot_that_stands_never_slides(float speed, float turn)
    {
        var (motion, _) = Make();
        List<(Vector3 Toes, bool Down)> last = null;
        var steps = 0;
        Walk(motion, speed, turn, 6f, () =>
        {
            var feet = motion.Feet.ToList();
            for (var i = 0; last != null && i < 4; i++)
            {
                if (feet[i].Down && last[i].Down)
                    Assert.True(Vector3.Distance(feet[i].Toes, last[i].Toes) < 0.001f);
                steps += feet[i].Down && !last[i].Down ? 1 : 0;
            }

            last = feet;
        });
        Assert.InRange(steps, 12, 90);
    }

    [Theory]
    [InlineData(BearAct.Roars, BearPosture.Up)]
    [InlineData(BearAct.Swipes, BearPosture.Up)]
    [InlineData(BearAct.Flinches, BearPosture.Dead)]
    [InlineData(BearAct.None, BearPosture.Lies)]
    [InlineData(BearAct.None, BearPosture.Eats)]
    public void The_bear_never_comes_apart_and_never_jumps(BearAct act, BearPosture posture)
    {
        var (motion, rest) = Make((x, z) => 0.15f * MathF.Sin(x) + 0.2f * MathF.Sin(z * 0.7f));
        Vector3[] last = null;
        Walk(motion, 1.4f, 0.2f, 7f, () =>
        {
            for (var i = 0; i < BearMotion.Count; i++)
            {
                Assert.True(float.IsFinite(motion.Places[i].LengthSquared()) && MathF.Abs(motion.Turns[i].Length() - 1f) < 0.01f);
                if (last != null)
                    Assert.True(Vector3.Distance(last[i], motion.Places[i]) < 0.35f, $"{BearMotion.Names[i]} jumped");
            }

            // Bones keep their length.
            foreach (var (a, b) in new[] { (0, 1), (1, 2), (2, 3), (3, 4), (5, 6), (9, 10), (10, 11), (13, 14), (14, 15), (16, 17), (17, 18), (19, 20), (20, 21) })
                Assert.Equal(Vector3.Distance(rest[a], rest[b]), Vector3.Distance(motion.Places[a], motion.Places[b]), 2);
            last = motion.Places.ToArray();
        }, (t, frame) => frame with { Act = t > 2f ? act : BearAct.None, ActSeconds = t - 2f, Posture = t > 2.2f ? posture : BearPosture.Up });
        Assert.True(posture != BearPosture.Dead || motion.Places[BearMotion.Chest].Y < 0.9f);
    }

    [Fact]
    public void Its_steps_are_those_measured_on_grizzlies()
    {
        Assert.InRange(BearMotion.Stands(1.2f), 0.58f, 0.68f);
        Assert.True(BearMotion.Stands(2.4f) < 0.5f); // The running walk begins where a foot stands less than half of the time.
        Assert.InRange(BearMotion.StrideSeconds(1.2f), 1f, 1.4f);
        Assert.True(BearMotion.StrideSeconds(8f) < 0.6f);
    }
}
