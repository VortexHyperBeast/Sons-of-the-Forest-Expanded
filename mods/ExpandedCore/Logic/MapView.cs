namespace ExpandedCore;

/// <summary>Which part of the map is seen, and where a place in the world lies on the screen. North is up.</summary>
public sealed class MapView
{
    public const float MostZoom = 12f;

    /// <summary>Half of the seen area's width and height, in units of the screen.</summary>
    private readonly float _halfWidth, _halfHeight;

    /// <summary>Half of the world's width and height, in meters.</summary>
    private readonly float _worldX, _worldZ;

    /// <summary>Units of the screen per meter at zoom 1, where the whole map fits the height.</summary>
    private readonly float _base;

    public MapView(float width, float height, float worldWidth, float worldHeight)
    {
        (_halfWidth, _halfHeight, _worldX, _worldZ) = (width / 2f, height / 2f, worldWidth / 2f, worldHeight / 2f);
        _base = Math.Min(width / worldWidth, height / worldHeight);
    }

    public float X { get; private set; }
    public float Z { get; private set; }
    public float Zoom { get; private set; } = 1f;
    public float Scale => _base * Zoom;

    public void Look(float x, float z, float zoom)
    {
        (X, Z, Zoom) = (x, z, Math.Clamp(zoom, 1f, MostZoom));
        Limit();
    }

    /// <summary>Moves the map by so many units of the screen.</summary>
    public void Pan(float right, float up) => Look(X - right / Scale, Z - up / Scale, Zoom);

    /// <summary>The place under the cursor stays there, as far as the edge allows it.</summary>
    public void ZoomAt(float screenX, float screenY, float factor)
    {
        var (x, z) = ToWorld(screenX, screenY);
        Zoom = Math.Clamp(Zoom * factor, 1f, MostZoom);
        (X, Z) = (x - screenX / Scale, z - screenY / Scale);
        Limit();
    }

    /// <summary>From the middle of the seen area.</summary>
    public (float X, float Y) ToScreen(float x, float z) => ((x - X) * Scale, (z - Z) * Scale);

    public (float X, float Z) ToWorld(float screenX, float screenY) => (X + screenX / Scale, Z + screenY / Scale);

    /// <param name="spare">Meters around it that count as well.</param>
    public bool Sees(Reach reach, float spare)
    {
        var (x, z) = (_halfWidth / Scale + spare, _halfHeight / Scale + spare);
        return reach.LowX <= X + x && reach.HighX >= X - x && reach.LowZ <= Z + z && reach.HighZ >= Z - z;
    }

    /// <summary>Never show nothing but the outside of the map.</summary>
    private void Limit()
    {
        var spareX = Math.Max(0f, _worldX - _halfWidth / Scale);
        var spareZ = Math.Max(0f, _worldZ - _halfHeight / Scale);
        (X, Z) = (Math.Clamp(X, -spareX, spareX), Math.Clamp(Z, -spareZ, spareZ));
    }
}

/// <summary>Turns the many points of a stroke drawn by hand into a few that look the same.</summary>
public static class Strokes
{
    public static List<(int X, int Z)> Simplify(IReadOnlyList<(float X, float Z)> points, float tolerance, int most)
    {
        var result = new List<(int, int)>();
        if (points.Count == 0)
            return result;
        List<int> keep;
        // Rougher and rougher until it is short enough.
        while ((keep = Keep(points, tolerance)).Count > most)
            tolerance = Math.Max(tolerance * 1.4f, 0.1f);
        foreach (var index in keep)
        {
            var point = ((int)MathF.Round(points[index].X), (int)MathF.Round(points[index].Z));
            if (result.Count == 0 || result[^1] != point)
                result.Add(point);
        }

        return result;
    }

    /// <summary>Douglas and Peucker: a point stays when leaving it out would move the line by more than the tolerance.</summary>
    private static List<int> Keep(IReadOnlyList<(float X, float Z)> points, float tolerance)
    {
        var keep = new SortedSet<int> { 0, points.Count - 1 };
        var parts = new Stack<(int From, int To)>();
        parts.Push((0, points.Count - 1));
        while (parts.Count > 0)
        {
            var (from, to) = parts.Pop();
            var (worst, at) = (tolerance, -1);
            for (var i = from + 1; i < to; i++)
            {
                var away = Distance(points[i].X, points[i].Z, points[from].X, points[from].Z, points[to].X, points[to].Z);
                if (away > worst)
                    (worst, at) = (away, i);
            }

            if (at < 0)
                continue;
            keep.Add(at);
            parts.Push((from, at));
            parts.Push((at, to));
        }

        return keep.ToList();
    }

    /// <summary>From a point to a piece of a line.</summary>
    public static float Distance(float x, float z, float ax, float az, float bx, float bz)
    {
        var (dx, dz) = (bx - ax, bz - az);
        var length = dx * dx + dz * dz;
        var along = length <= 0f ? 0f : Math.Clamp(((x - ax) * dx + (z - az) * dz) / length, 0f, 1f);
        var (ex, ez) = (x - ax - along * dx, z - az - along * dz);
        return MathF.Sqrt(ex * ex + ez * ez);
    }
}

/// <summary>Which mark is meant when somebody points at the map.</summary>
public static class MarkFinder
{
    /// <summary>In meters from the place to the mark, for a line to its nearest point.</summary>
    public static float Distance(Mark mark, float x, float z)
    {
        var nearest = MathF.Sqrt((mark.X - x) * (mark.X - x) + (mark.Z - z) * (mark.Z - z));
        if (mark.Kind != MarkKind.Line)
            return nearest;
        var (lastX, lastZ) = (mark.X, mark.Z);
        foreach (var (nextX, nextZ) in mark.Path().Skip(1))
        {
            nearest = Math.Min(nearest, Strokes.Distance(x, z, lastX, lastZ, nextX, nextZ));
            (lastX, lastZ) = (nextX, nextZ);
        }

        return nearest;
    }

    /// <summary>The nearest mark under the cursor, 0 if there is none. Symbols and texts lie above lines.</summary>
    /// <param name="scale">Units of the screen per meter.</param>
    public static int At(IEnumerable<KeyValuePair<int, Mark>> marks, float x, float z, float scale)
    {
        const float symbol = 30f, letter = 7f, text = 18f, line = 12f, below = 1000f;
        var (best, found) = (float.MaxValue, 0);
        foreach (var (id, mark) in marks)
        {
            float away;
            switch (mark.Kind)
            {
                case MarkKind.Symbol:
                    // A pin stands on its place, so its middle is higher.
                    away = Distance(mark, x, z - (mark.Shape == 0 ? 19f / scale : 0f)) * scale;
                    if (away > symbol)
                        continue;
                    break;
                case MarkKind.Text:
                    var (right, up) = (Math.Abs(mark.X - x) * scale, Math.Abs(mark.Z - z) * scale);
                    if (up > text || right > text + mark.Text.Length * letter)
                        continue;
                    away = up;
                    break;
                default:
                    away = Distance(mark, x, z) * scale;
                    if (away > line)
                        continue;
                    away += below;
                    break;
            }

            if (away < best)
                (best, found) = (away, id);
        }

        return found;
    }
}
