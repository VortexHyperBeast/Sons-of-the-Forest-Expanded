namespace ExpandedCore;

/// <summary>Where a pulled cart goes: its bar follows the hitch in front of it, the way a real trailer does.</summary>
public static class Trailer
{
    /// <summary>Further it would stand in the wheels of the cart in front. Only happens when driving backwards.</summary>
    public const float MostBend = 75f;

    /// <param name="X">Middle of the cart.</param>
    /// <param name="Yaw">Degrees, 0 looks along z, 90 along x.</param>
    public readonly record struct Pose(float X, float Z, float Yaw);

    /// <param name="bar">From the hitch to the middle of the pulled cart.</param>
    /// <param name="frontYaw">Where the cart in front looks.</param>
    public static Pose Follow(Pose now, float hitchX, float hitchZ, float bar, float frontYaw)
    {
        var (dx, dz) = (hitchX - now.X, hitchZ - now.Z);
        // Right on the hitch there is no direction to go by.
        var yaw = dx * dx + dz * dz < 0.0001f ? now.Yaw : MathF.Atan2(dx, dz) * 180f / MathF.PI;
        yaw = frontYaw + Math.Clamp(Turn(frontYaw, yaw), -MostBend, MostBend);
        var angle = yaw * MathF.PI / 180f;
        return new Pose(hitchX - MathF.Sin(angle) * bar, hitchZ - MathF.Cos(angle) * bar, Turn(0f, yaw));
    }

    /// <summary>The short way from one direction to another, -180 to 180.</summary>
    public static float Turn(float from, float to)
    {
        var turn = (to - from) % 360f;
        return turn > 180f ? turn - 360f : turn < -180f ? turn + 360f : turn;
    }
}
