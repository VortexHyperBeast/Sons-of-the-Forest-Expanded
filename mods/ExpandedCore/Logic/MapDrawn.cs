using System.Numerics;

namespace ExpandedCore;

/// <summary>
/// The numbers that were last written to a picture. Every write goes through the game and makes it build its canvas anew, so the
/// map only writes what has changed.
/// </summary>
public struct Written
{
    private float _a, _b, _c;
    private bool _known;

    /// <returns>True when it has to be written now. Counted from the last write, so that many small steps add up.</returns>
    /// <param name="tolerance">So much of a difference cannot be seen. 0: every difference counts.</param>
    public bool Changes(float a, float b = 0f, float c = 0f, float tolerance = 0f)
    {
        if (_known && Math.Abs(a - _a) <= tolerance && Math.Abs(b - _b) <= tolerance && Math.Abs(c - _c) <= tolerance)
            return false;
        (_a, _b, _c, _known) = (a, b, c, true);
        return true;
    }

    public void Forget() => _known = false;
}

/// <summary>A rectangle whose questions stay in our own code: those of Unity's own are calls into the game.</summary>
public readonly record struct Area(float X, float Y, float Width, float Height)
{
    public bool Contains(float x, float y) => x >= X - Width / 2f && x < X + Width / 2f && y >= Y - Height / 2f && y < Y + Height / 2f;
}

/// <summary>The part of the world a marking covers, in meters.</summary>
public readonly record struct Reach(float LowX, float LowZ, float HighX, float HighZ)
{
    public static Reach Of(Mark mark)
    {
        var (lowX, lowZ, highX, highZ) = ((float)mark.X, (float)mark.Z, (float)mark.X, (float)mark.Z);
        if (mark.Kind == MarkKind.Line)
        {
            foreach (var (x, z) in mark.Path())
                (lowX, lowZ, highX, highZ) = (Math.Min(lowX, x), Math.Min(lowZ, z), Math.Max(highX, x), Math.Max(highZ, z));
        }

        return new Reach(lowX, lowZ, highX, highZ);
    }
}

/// <summary>How the map of the GPS is turned against its screen.</summary>
public static class Upright
{
    /// <summary>What turns a thing in the parent so that it stands like the screen.</summary>
    public static Quaternion Between(Quaternion parent, Quaternion screen) => Quaternion.Conjugate(parent) * screen;

    /// <summary>In degrees.</summary>
    public static float Angle(Quaternion one, Quaternion other) =>
        MathF.Acos(Math.Min(Math.Abs(Quaternion.Dot(one, other)), 1f)) * 2f * 180f / MathF.PI;
}
