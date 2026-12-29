using System.Numerics;

namespace ExpandedCore;

/// <summary>A strip of even ground: where it begins, and the way to roll.</summary>
public readonly record struct GyroStrip(Vector3 Start, float Yaw, float Cost)
{
    public const float Length = 130f;

    public Vector3 Ahead => GyroFlight.Axes(Yaw, 0f, 0f).Forward;

    /// <summary>The best strip near a place, null if there is none.</summary>
    /// <param name="ground">Height of the ground, or null where nobody can roll: water, or outside of the island.</param>
    public static GyroStrip? Find(Vector3 near, float reach, Func<Vector3, float?> ground, Func<GyroStrip, bool> isFree)
    {
        const float grid = 25f;
        var found = new List<GyroStrip>();
        for (var x = -reach; x <= reach; x += grid)
        {
            for (var z = -reach; z <= reach; z += grid)
            {
                if (x * x + z * z > reach * reach || ground(near + new Vector3(x, 0f, z)) is not { } height)
                    continue;
                for (var yaw = -180f; yaw < 180f; yaw += 30f)
                {
                    var strip = new GyroStrip((near + new Vector3(x, 0f, z)) with { Y = height }, yaw, 0f);
                    if (strip.Judge(ground) is { } cost)
                        found.Add(strip with { Cost = cost + MathF.Sqrt(x * x + z * z) * 0.005f });
                }
            }
        }

        foreach (var strip in found.OrderBy(s => s.Cost).Take(60))
        {
            if (isFree(strip))
                return strip;
        }

        return null;
    }

    /// <summary>Lower is better, null is not possible.</summary>
    private float? Judge(Func<Vector3, float?> ground)
    {
        var ahead = Ahead;
        var aside = new Vector3(ahead.Z, 0f, -ahead.X) * 3f;
        if (ground(Start + ahead * Length) is not { } end)
            return null;
        var slope = (end - Start.Y) / Length;
        if (Math.Abs(slope) > 0.1f)
            return null;
        var rough = 0f;
        for (var way = 0f; way <= Length; way += 10f)
        {
            var line = Start.Y + slope * way;
            if (ground(Start + ahead * way + aside) is not { } right || ground(Start + ahead * way - aside) is not { } left)
                return null;
            rough = Math.Max(rough, Math.Max(Math.Abs(right - line), Math.Abs(left - line)));
            if (rough > 1.2f)
                return null;
        }

        // Hills in the way when it comes in and when it climbs.
        var hills = 0f;
        for (var way = 30f; way <= 210f; way += 30f)
        {
            hills = Math.Max(hills, (ground(Start - ahead * way) ?? 0f) + 8f - (Start.Y + 3f + GyroPilot.Slope * way));
            hills = Math.Max(hills, (ground(Start + ahead * (Length + way)) ?? 0f) + 8f - (end + 12f + 0.1f * way));
        }

        return rough * 3f + Math.Abs(slope) * 20f + Math.Max(0f, hills);
    }
}

/// <summary>
/// Flies by itself, for tests: takes off from a strip, goes around it once and lands on it again. It has no more than a player has: the lever,
/// the stick and the rudder.
/// </summary>
public sealed class GyroPilot
{
    /// <summary>How steeply it comes in.</summary>
    public const float Slope = 0.16f;

    private const float ComesInFrom = 230f;
    private const float FliesAt = 55f;

    /// <summary>Without power it still floats this far, so the lever goes down before the strip begins.</summary>
    private const float FloatsFor = 120f;

    private readonly GyroStrip _strip;
    private readonly Func<Vector3, float?> _ground;
    private bool _lands;

    public GyroPilot(GyroStrip strip, Func<Vector3, float?> ground) => (_strip, _ground) = (strip, ground);

    public string Doing { get; private set; } = "rolls";

    /// <summary>The wheels left the ground by themselves, and it climbed.</summary>
    public bool TookOff { get; private set; }

    public void Land() => _lands = true;

    public GyroInput Next(GyroFlight gyro)
    {
        var ahead = _strip.Ahead;
        var right = new Vector3(ahead.Z, 0f, -ahead.X);
        var from = gyro.Position - _strip.Start;
        var along = Vector3.Dot(from, ahead);
        var aside = Vector3.Dot(from, right);
        if (!TookOff)
        {
            if (gyro.Height > 12f)
                TookOff = true;
            Doing = gyro.OnGround ? "rolls" : "climbs";
            var pull = gyro.Speed > 9f ? 0.45f : 0f;
            return new GyroInput(1f, pull, Steer(gyro, _strip.Yaw - Math.Clamp(aside * 2f, -15f, 15f)));
        }

        if (Doing is "comes in" or "rolls out")
            return ComeIn(gyro, along, aside);

        var gate = _strip.Start - ahead * ComesInFrom;
        var way = gate - gyro.Position;
        var flat = MathF.Sqrt(way.X * way.X + way.Z * way.Z);
        if (_lands && along is < -170f and > -420f && Math.Abs(aside) < 90f && Math.Abs(Off(gyro, _strip.Yaw)) < 60f)
        {
            Doing = "comes in";
            return ComeIn(gyro, along, aside);
        }

        Doing = _lands ? "flies to the strip" : "goes around";
        // From far behind the gate, so that it already looks at the strip when it gets there.
        var behind = gate - ahead * Math.Clamp(flat * 0.5f, 0f, 150f);
        way = behind - gyro.Position;
        var wanted = MathF.Atan2(way.X, way.Z) * 180f / MathF.PI;
        // Never lower than a safe height over what comes next.
        var top = _strip.Start.Y + 3f + Slope * ComesInFrom;
        for (var t = 0f; t <= 5f; t += 1f)
            top = Math.Max(top, (_ground(gyro.Position + gyro.Velocity * t) ?? 0f) + FliesAt);
        // What lies inside of its turning circle it can only reach from further away.
        var turn = flat < 260f && Math.Abs(Off(gyro, wanted)) > 60f ? 0f : Steer(gyro, wanted) * 0.8f;
        return Hold(gyro, top, turn);
    }

    private GyroInput ComeIn(GyroFlight gyro, float along, float aside)
    {
        var turn = Steer(gyro, _strip.Yaw - Math.Clamp(aside * 1.2f, -35f, 35f));
        if (gyro.OnGround)
        {
            Doing = "rolls out";
            return new GyroInput(-1f, 0f, turn);
        }

        if (gyro.Height < 12f && along > -FloatsFor)
            return new GyroInput(-1f, gyro.Height < 3f ? 0.35f : 0f, turn * 0.5f);
        return Hold(gyro, _strip.Start.Y + 8f + Slope * Math.Max(0f, -FloatsFor - along), turn);
    }

    /// <summary>To a height, not too fast up or down.</summary>
    private static GyroInput Hold(GyroFlight gyro, float height, float turn)
    {
        var climb = Math.Clamp((height - gyro.Position.Y) * 0.35f, -5f, 5f) - gyro.Velocity.Y;
        var lever = Math.Clamp(0.57f + climb * 0.12f, 0.15f, 1f);
        var nose = gyro.Speed < 16f ? 0f : Math.Clamp(climb * 0.06f, -0.3f, 0.3f);
        return new GyroInput(Math.Clamp((lever - gyro.Power) * 4f, -1f, 1f), nose, turn);
    }

    private static float Off(GyroFlight gyro, float yaw) => GyroFlight.Wrap(yaw - gyro.Yaw);

    private static float Steer(GyroFlight gyro, float yaw) => Math.Clamp(Off(gyro, yaw) / 25f, -1f, 1f);
}
