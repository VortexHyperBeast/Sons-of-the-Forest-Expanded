namespace ExpandedCore;

public readonly record struct RopeSpot(float X, float Y, float Z)
{
    public static RopeSpot operator +(RopeSpot a, RopeSpot b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static RopeSpot operator -(RopeSpot a, RopeSpot b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static RopeSpot operator *(RopeSpot a, float b) => new(a.X * b, a.Y * b, a.Z * b);
    public float Length => MathF.Sqrt(X * X + Y * Y + Z * Z);
    public float To(RopeSpot other) => (other - this).Length;
}

/// <summary>The part of a rope somebody can ride: he jumps up at the start and lets go at the end.</summary>
public sealed record Ride(RopeSpot Start, RopeSpot End, RopeSpot StartGround, RopeSpot EndGround)
{
    public float Length => Start.To(End);
    public RopeSpot At(float metres) => Start + (End - Start) * (Length < 0.01f ? 1f : Math.Clamp(metres / Length, 0f, 1f));
    /// <summary>Metres down for each metre along.</summary>
    public float Slope => Length < 0.01f ? 0f : (Start.Y - End.Y) / Length;
}

/// <summary>How cannibals use the ropes players put up. Only numbers, no game types.</summary>
public static class ZipRules
{
    public const float Hang = 2.2f; // From the rope to the feet of whoever hangs on it.
    public const float Step = 3f;
    public const float MostToStart = 40f;
    public const float Arrived = 3f;
    public const float Apart = 6f;
    public const float ApartSeconds = 2.5f;
    public const int MostOnRope = 2;
    public const float JumpSeconds = 0.7f;
    public const float LandSeconds = 0.6f;
    private const float Reach = 4.8f; // The rope over the ground where he jumps up...
    private const float Drop = 4.2f; // ...and where he lets go.
    private const float Clearance = Hang + 0.2f;
    private const float Shortest = 12f;
    private const float Runs = 5.5f;
    private const float Extra = 2.5f; // Jumping up and letting go.
    private const float Worth = 3f;
    private const float Slowest = 4f;
    private const float Fastest = 14f;

    /// <param name="ground">Height of the ground under each point of <see cref="Points"/>, null where nobody can stand (water, a cliff).</param>
    /// <returns>Null when nobody can ride it.</returns>
    public static Ride Find(IReadOnlyList<RopeSpot> rope, IReadOnlyList<float?> ground)
    {
        // Longest part on which the feet never touch the ground, from a place where one can reach the rope to one where one can let go.
        Ride best = null;
        for (var from = 0; from < rope.Count - 1; from++)
        {
            if (ground[from] is not { } low || Over(rope, from, low) is < 1.2f or > Reach)
                continue;
            for (var to = from + 1; to < rope.Count; to++)
            {
                if (ground[to] is { } there)
                {
                    var over = Over(rope, to, there);
                    var length = rope[from].To(rope[to]);
                    if (over is >= 1.2f and <= Drop && length >= Shortest && (best == null || length > best.Length))
                        best = new Ride(rope[from], rope[to], rope[from] with { Y = low }, rope[to] with { Y = there });
                    if (over < Clearance && rope[from].To(rope[to]) > Step * 2f)
                        break;
                }
            }
        }

        return best != null && best.Slope >= -0.02f ? best : null;
    }

    /// <summary>For the log: how high the rope hangs, point by point. "-" where nobody can stand.</summary>
    public static string Heights(IReadOnlyList<RopeSpot> rope, IReadOnlyList<float?> ground) =>
        FormattableString.Invariant($"{rope[0].To(rope[^1]):0} m long, {rope[0].Y - rope[^1].Y:0} m down, over the ground ") +
        string.Join(" ", rope.Select((_, i) => ground[i] is { } low ? Over(rope, i, low).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "-"));

    private static float Over(IReadOnlyList<RopeSpot> rope, int i, float ground) => rope[i].Y - ground;

    /// <summary>From the higher end to the lower one, a point every few metres.</summary>
    public static List<RopeSpot> Points(RopeSpot a, RopeSpot b)
    {
        var (top, low) = a.Y >= b.Y ? (a, b) : (b, a);
        var count = Math.Clamp((int)MathF.Ceiling(top.To(low) / Step), 1, 60);
        return Enumerable.Range(0, count + 1).Select(i => top + (low - top) * (i / (float)count)).ToList();
    }

    public static float Faster(float speed, float slope, float seconds) =>
        Math.Clamp(speed + (9.81f * slope * 0.8f + (speed < Slowest ? 6f : -0.6f)) * seconds, MathF.Min(speed, Slowest), Fastest);

    public static float Seconds(Ride ride)
    {
        var (speed, way, time) = (1.5f, 0f, 0f);
        while (way < ride.Length && time < 60f)
        {
            speed = Faster(speed, ride.Slope, 0.1f);
            way += speed * 0.1f;
            time += 0.1f;
        }

        return time;
    }

    /// <summary>Seconds he gains by the rope on his way to somebody. Below 0: he is faster on foot.</summary>
    public static float Gain(RopeSpot from, RopeSpot goal, Ride ride, float seconds)
    {
        var toStart = from.To(ride.StartGround);
        if (toStart > MostToStart)
            return -1f;
        return (from.To(goal) - toStart - ride.EndGround.To(goal)) / Runs - seconds - Extra;
    }

    public static bool Takes(float gain) => gain >= Worth;

    /// <param name="others">How far each other rider already is.</param>
    public static bool Free(IReadOnlyCollection<float> others, float sinceLast, bool playerOnIt) =>
        !playerOnIt && others.Count < MostOnRope && sinceLast >= ApartSeconds && others.All(o => o >= Apart);

    /// <summary>A hit makes him let go.</summary>
    public static bool Falls(float healthBefore, float health) => health < healthBefore - 0.5f;
}
