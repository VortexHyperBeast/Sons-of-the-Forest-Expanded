namespace ExpandedCore;

/// <summary>Along the corners of a way, flat. The height comes from the ground.</summary>
public sealed class PathWalk
{
    /// <summary>Somebody who has not come this far after <see cref="Patience"/> seconds is not moved by the game.</summary>
    public const float Headway = 0.4f;
    public const float Patience = 1.2f;

    private const float LeastPace = 0.7f, MostPace = 1.4f;

    private readonly IReadOnlyList<(float X, float Y, float Z)> _corners;
    private int _next;

    public PathWalk(IReadOnlyList<(float X, float Y, float Z)> corners) => _corners = corners;

    public bool Over => _next >= _corners.Count;

    /// <summary>Height of the way where he goes next.</summary>
    public float Height => _corners.Count == 0 ? 0f : _corners[Math.Min(_next, _corners.Count - 1)].Y;

    /// <summary>His own steps count as long as they fit the speed, so that the feet do not slide. Somebody who does not step is pushed.</summary>
    public static float Pace(float stepped, float speed, float seconds) => Math.Clamp(stepped, LeastPace * speed * seconds, MostPace * speed * seconds);

    /// <returns>Where he is after going this far.</returns>
    public (float X, float Z) Step(float x, float z, float metres)
    {
        while (!Over)
        {
            var (dx, dz) = (_corners[_next].X - x, _corners[_next].Z - z);
            var left = MathF.Sqrt(dx * dx + dz * dz);
            if (left > metres)
                return (x + dx / left * metres, z + dz / left * metres);
            (x, z) = (_corners[_next].X, _corners[_next].Z);
            metres -= left;
            _next++;
        }

        return (x, z);
    }
}
