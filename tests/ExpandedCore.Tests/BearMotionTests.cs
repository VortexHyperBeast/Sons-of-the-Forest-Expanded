using System.Numerics;
using ExpandedCore;
using Xunit;

public class BearMotionTests
{
    private const float Frame = 1f / 60f;
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Bear");
    private static readonly BearMoves Moves = Read("bear-moves.bin", BearMoves.Read);

    private static T Read<T>(string name, Func<Stream, T> reads)
    {
        using var file = File.OpenRead(Path.Combine(Folder, name));
        return reads(file);
    }

    private static BearMotion Make(Func<float, float, float> ground = null) => new(Moves, ground ?? ((_, _) => 0f), BearLook.Scale);

    /// <summary>Lets it go ahead at this speed and looks at every frame.</summary>
    private static void Go(BearMotion motion, float speed, float turn, float seconds, Action<float, Vector3> look, Func<float, BearFrame, BearFrame> change = null)
    {
        var (place, yaw) = (Vector3.Zero, 0f);
        for (var t = 0f; t < seconds; t += Frame)
        {
            yaw += turn * Frame;
            place += new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)) * Math.Min(speed, t * 5f) * Frame;
            var frame = new BearFrame { Place = place, Yaw = yaw, Side = 1 };
            motion.Step(change?.Invoke(t, frame) ?? frame, Frame);
            look(t, place);
        }
    }

    [Fact]
    public void Every_look_has_its_model()
    {
        Assert.Equal(BearLook.All.Length, BearLook.All.Select(l => l.Name).Distinct().Count());
        foreach (var name in BearLook.All.Select(l => l.File).Distinct())
        {
            var bear = Read(name + ".bin", BearShape.Read);
            Assert.True(File.Exists(Path.Combine(Folder, name + "-colour.jpg")) && File.Exists(Path.Combine(Folder, name + "-bumps.jpg")));
            Assert.Equal(Moves.Bones, bear.Bones);
            Assert.InRange(bear.Count, 1000, 100000);
            Assert.All(bear.Triangles, i => Assert.InRange(i, 0, bear.Count - 1));
            Assert.All(bear.BoneOf, b => Assert.InRange(b, 0, bear.Bones.Length - 1));
            Assert.True(Enumerable.Range(0, bear.Count).All(i => bear.Weights.Skip(i * 4).Take(4).Sum(w => w) == 255));
            Assert.All(bear.Points, p => Assert.InRange(p, -3f, 3f));
        }

        Assert.Equal(BearLook.All[1], BearLook.Of(BearLook.All.Length + 1));
        Assert.Equal(BearLook.All[^1], BearLook.Of(-1));
    }

    [Theory]
    [InlineData(1f, 0f, "Walk")]
    [InlineData(1f, 0.5f, "Walk")]
    [InlineData(4f, 0f, "Trot")]
    [InlineData(8f, 0f, "Run")]
    [InlineData(12f, 0f, "Sprint")]
    public void Feet_go_with_the_ground(float speed, float turn, string gait)
    {
        var motion = Make();
        var stretch = Read("grizzly.bin", BearShape.Read).Stretch;
        var feet = new[] { "LFLegDigit11", "RFLegDigit11", "LBLegDigit11", "RBLegDigit11" }.Select(n => Array.IndexOf(Moves.Bones, n)).ToArray();
        var last = new Vector3[4];
        var slides = new List<float>();
        Go(motion, speed, turn, 6f, (t, place) =>
        {
            for (var i = 0; i < 4; i++)
            {
                var toes = place + Vector3.Transform(motion.Places[feet[i]] * new Vector3(stretch[0], stretch[1], stretch[2]) * BearLook.Scale, motion.Stands);
                if (t > 4f && toes.Y < 0.06f && last[i].Y < 0.06f)
                    slides.Add(Vector3.Distance(toes, last[i]) / Frame);
                last[i] = toes;
            }
        });
        Assert.Equal(gait, motion.Doing);
        Assert.NotEmpty(slides);
        // The middle one: a foot also is near the ground when it comes down and when it leaves.
        Assert.True(slides.OrderBy(s => s).ElementAt(slides.Count / 2) < speed * 0.25f, $"{slides.OrderBy(s => s).ElementAt(slides.Count / 2)} of {speed}");
    }

    [Theory]
    [InlineData(BearAct.Roars, BearPosture.Up, 0f)]
    [InlineData(BearAct.Swipes, BearPosture.Up, 0f)]
    [InlineData(BearAct.Swipes, BearPosture.Up, 7f)]
    [InlineData(BearAct.Flinches, BearPosture.Up, 0f)]
    [InlineData(BearAct.None, BearPosture.Lies, 0f)]
    [InlineData(BearAct.None, BearPosture.Eats, 0f)]
    [InlineData(BearAct.Growls, BearPosture.Dead, 1f)]
    public void It_never_jumps_from_one_pose_to_another(BearAct act, BearPosture posture, float speed)
    {
        var motion = Make((x, z) => 0.15f * MathF.Sin(x) + 0.2f * MathF.Sin(z * 0.7f));
        Vector3[] last = null;
        Go(motion, speed, 0.2f, 14f, (t, _) =>
        {
            for (var i = 0; i < Moves.Bones.Length; i++)
            {
                Assert.True(float.IsFinite(motion.Places[i].LengthSquared()) && MathF.Abs(motion.Turns[i].Length() - 1f) < 0.01f);
                Assert.True(last == null || Vector3.Distance(last[i], motion.Places[i]) < 0.4f, $"{Moves.Bones[i]} jumped at {t} in {motion.Doing}");
            }

            last = motion.Places.ToArray();
        }, (t, frame) => frame with { Act = t is > 2f and < 5.5f ? act : BearAct.None, ActSeconds = t - 2f, Posture = t > 2.2f && (t < 9f || posture == BearPosture.Dead) ? posture : BearPosture.Up, LooksAt = t > 3f ? new Vector3(5f, 1f, 5f) : null });
    }

    [Theory]
    [InlineData(-1, 0f)]
    [InlineData(1, 0f)]
    [InlineData(1, 7f)]
    public void The_paw_lands_when_the_player_is_hurt(int side, float speed)
    {
        var motion = Make();
        var paws = new[] { "LFLegDigit11", "RFLegDigit11" }.Select(n => Array.IndexOf(Moves.Bones, n)).ToArray();
        var highest = (At: 0f, Up: 0f);
        var lands = 0f;
        Go(motion, speed, 0f, 3.5f, (t, _) =>
        {
            var up = paws.Max(p => motion.Places[p].Y);
            if (t < 2f)
                return;
            if (up > highest.Up)
                (highest, lands) = ((t, up), 0f);
            else if (lands == 0f && up < highest.Up * 0.75f)
                lands = t - 2f;
        }, (t, frame) => frame with { Act = t > 2f ? BearAct.Swipes : BearAct.None, ActSeconds = t - 2f, Side = side });
        Assert.True(highest.Up > 0.8f, $"only {highest.Up} m up");
        Assert.True(MathF.Abs(lands - BearRules.SwipeHits) < 0.15f, $"lands after {lands} s");
    }

    [Fact]
    public void It_stands_up_to_roar_and_gets_up_after_it_lay()
    {
        var motion = Make();
        var heads = new Dictionary<int, float>();
        Go(motion, 0f, 0f, 20f, (t, _) => heads[(int)(t * 10f)] = motion.Places[motion.Head].Y,
            (t, frame) => frame with { Act = t is > 1f and < 4f ? BearAct.Roars : BearAct.None, ActSeconds = t - 1f, Posture = t is > 6f and < 12f ? BearPosture.Lies : BearPosture.Up });
        Assert.True(heads[25] > heads[5] + 0.7f, "did not stand up");
        Assert.InRange(heads[55], heads[5] - 0.25f, heads[5] + 0.25f);
        Assert.True(heads[110] < 0.7f, "does not lie");
        Assert.InRange(heads[190], heads[5] - 0.25f, heads[5] + 0.25f);
    }

    [Fact]
    public void A_bear_that_was_dead_before_somebody_came_lies_there()
    {
        var motion = Make();
        motion.Step(new BearFrame { Posture = BearPosture.Dead }, Frame);
        Assert.True(motion.Places[motion.Hips].Y < 0.5f);
    }
}
