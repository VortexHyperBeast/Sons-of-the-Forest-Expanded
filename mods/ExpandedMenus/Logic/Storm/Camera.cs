using System.Numerics;

namespace ExpandedMenus.Storm;

/// <summary>Where the picture is seen from: the helicopter is at 0,0,0 and flies along z, y is up.</summary>
public readonly struct Camera
{
    public readonly Vector3 At, Right, Up, Ahead;

    /// <summary>How large something 1 m wide and 1 m away is on the screen (its height is 1).</summary>
    public readonly float Zoom;

    public const float Near = 0.5f;

    public Camera(Vector3 at, float yaw, float pitch, float roll, float zoom)
    {
        At = at;
        Zoom = zoom;
        Ahead = new Vector3(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, Ahead));
        var up = Vector3.Cross(Ahead, right);
        Right = right * MathF.Cos(roll) + up * MathF.Sin(roll);
        Up = up * MathF.Cos(roll) - right * MathF.Sin(roll);
    }

    /// <summary>Looks at a place that is to appear at a given spot of the screen.</summary>
    public static Camera LookingAt(Vector3 from, Vector3 at, Vector2 spot, float roll, float zoom)
    {
        var way = at - from;
        var yaw = MathF.Atan2(way.X, way.Z) - MathF.Atan(spot.X / zoom);
        var pitch = MathF.Atan2(way.Y, MathF.Sqrt(way.X * way.X + way.Z * way.Z)) - MathF.Atan(spot.Y / zoom);
        return new Camera(from, yaw, pitch, roll, zoom);
    }

    /// <summary>The place on the screen, and how far away it is in z.</summary>
    public Vector3 See(Vector3 world)
    {
        var way = world - At;
        var far = Vector3.Dot(way, Ahead);
        var by = Zoom / MathF.Max(far, Near);
        return new Vector3(Vector3.Dot(way, Right) * by, Vector3.Dot(way, Up) * by, far);
    }

    /// <summary>The direction from the eye through a spot of the screen, not of length 1.</summary>
    public Vector3 Through(float x, float y) => Ahead * Zoom + Right * x + Up * y;
}
