using System.Numerics;

namespace ExpandedCore;

/// <summary>How many logs fit on a shoulder, and where the third and fourth lie.</summary>
public static class LogPile
{
    public const int Most = 4;

    private const float SmallestStep = 0.05f; // Metres. Closer than this the two logs of the game do not lie side by side.
    private const float UsualThickness = 0.3f;
    private const float Flat = 0.35f; // Below this the direction is more sideways than up or down.

    /// <summary>Room for how many. Switched off, whoever still carries more keeps them until they are put down: no log may vanish.</summary>
    public static int Room(bool on, int usual, int carried) => on || carried > usual ? Math.Max(usual, Most) : usual;

    /// <summary>
    /// From the two logs of the game to the two on top of them, so that the four lie together. When the two are already
    /// one above the other, the new ones go to the side that is away from the head.
    /// </summary>
    /// <param name="first">Middle of the first log.</param>
    /// <param name="second">Middle of the second log.</param>
    /// <param name="along">The direction of the logs.</param>
    /// <param name="head">Where the eyes of whoever carries them are.</param>
    public static Vector3 Step(Vector3 first, Vector3 second, Vector3 along, Vector3 head)
    {
        along = Vector3.Normalize(along);
        var across = Across(second - first, along);
        var thickness = across.Length();
        if (thickness < SmallestStep)
        {
            thickness = UsualThickness;
            across = Vector3.Cross(along, Math.Abs(along.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX);
        }

        var step = Vector3.Normalize(Vector3.Cross(along, across));
        var turn = Math.Abs(step.Y) >= Flat ? step.Y : Vector3.Dot(step, (first + second) / 2f - head);
        return step * (turn < 0f ? -thickness : thickness);
    }

    private static Vector3 Across(Vector3 way, Vector3 along) => way - along * Vector3.Dot(way, along);
}
