using System.Numerics;

namespace ExpandedCore;

/// <summary>How many logs fit on a shoulder, and where the third and fourth lie.</summary>
public static class LogPile
{
    public const int Most = 4;

    private const float SmallestStep = 0.05f; // Metres. Closer than this the two logs of the game are no pile.
    private const float Upright = 0.75f; // The game's two lie one above the other, 0.92 of their distance is up. Less: the arms are moving.
    private const float Reach = 0.8f; // How far from the head a log on the shoulder can be, sideways and in height.
    private const float Lean = 12f; // Degrees. The third leans this far away from the head, so that it hides less of the view.
    private const float Beside = 60f; // Degrees further out the fourth touches both the second and the third.

    /// <summary>The middle of a log, and how far it is turned around itself, in degrees: four logs with the same bark in the same place look copied.</summary>
    public readonly record struct Place(Vector3 Middle, float Turned);

    /// <summary>Room for how many. Switched off, whoever still carries more keeps them until they are put down: no log may vanish.</summary>
    public static int Room(bool on, int usual, int carried) => on || carried > usual ? Math.Max(usual, Most) : usual;

    /// <summary>
    /// The third log lies on the upper one of the game's two, the fourth beside it on the side away from the head. Beside the lower
    /// one is no room: there is the right hand, and the forearm below it. Null as long as the two do not lie on the shoulder.
    /// </summary>
    /// <param name="first">Middle of the first log.</param>
    /// <param name="second">Middle of the second log.</param>
    /// <param name="along">The direction of the logs.</param>
    /// <param name="head">Where the head of whoever carries them is.</param>
    public static (Place Third, Place Fourth)? OnTop(Vector3 first, Vector3 second, Vector3 along, Vector3 head)
    {
        along = Vector3.Normalize(along);
        var up = Across(second - first, along);
        var upper = second;
        if (up.Y < 0f)
            (up, upper) = (-up, first);
        var apart = up.Length();
        var fromHead = (first + second) / 2f - head;
        if (apart < SmallestStep || up.Y < apart * Upright || Math.Abs(fromHead.Y) > Reach || new Vector2(fromHead.X, fromHead.Z).Length() > Reach)
            return null;
        var side = Vector3.Normalize(Vector3.Cross(along, up)) * apart;
        if (Vector3.Dot(side, fromHead) < 0f)
            side = -side;
        // A little forward and backward, as somebody would pile them up.
        return (new Place(upper + Towards(Lean) + along * 0.04f, 95f), new Place(upper + Towards(Lean + Beside) - along * 0.05f, 200f));

        Vector3 Towards(float degrees)
        {
            var angle = degrees * MathF.PI / 180f;
            return up * MathF.Cos(angle) + side * MathF.Sin(angle);
        }
    }

    /// <summary>The way from the line through a log to a point: more than the log is thick means that the point is not in it.</summary>
    public static float Clear(Vector3 middle, Vector3 along, float half, Vector3 point)
    {
        along = Vector3.Normalize(along);
        var way = point - middle;
        return Vector3.Distance(way, along * Math.Clamp(Vector3.Dot(way, along), -half, half));
    }

    private static Vector3 Across(Vector3 way, Vector3 along) => way - along * Vector3.Dot(way, along);
}
