namespace ExpandedCore;

/// <summary>
/// The symbols of the map, drawn by calculation: no picture files, and nothing taken from the game or from other mods.
/// Every shape is a function that says how far a point is from its edge (inside is negative), in a square from -1 to 1.
/// White inside with a black rim, so that any color can be laid over it.
/// </summary>
public static class Symbols
{
    public const int Cell = 64;
    public const int Columns = 8;
    public const int Rows = 4;

    /// <summary>The first ones can be chosen by players, the others belong to the mod itself.</summary>
    public const int ForPlayers = 16;

    private const float Rim = 0.13f;
    private const float ToolRim = 0f;

    private static readonly (string Name, Func<float, float, float> Shape, float Rim)[] All =
    {
        ("pin", (x, y) => Without(Either(Circle(x, y, 0f, 0.28f, 0.5f), Area(x, y, -0.46f, 0.1f, 0.46f, 0.1f, 0f, -0.82f)), Circle(x, y, 0f, 0.28f, 0.19f)), Rim),
        ("dot", (x, y) => Circle(x, y, 0f, 0f, 0.5f), Rim),
        ("ring", (x, y) => MathF.Abs(Circle(x, y, 0f, 0f, 0.55f)) - 0.15f, Rim),
        ("square", (x, y) => Rect(x, y, 0f, 0f, 0.5f, 0.5f), Rim),
        ("star", (x, y) => Area(x, y, StarPoints), Rim),
        ("heart", (x, y) => Either(Circle(x, y, -0.32f, 0.24f, 0.36f), Circle(x, y, 0.32f, 0.24f, 0.36f), Area(x, y, -0.62f, 0.05f, 0f, 0.35f, 0.62f, 0.05f, 0f, -0.72f)), Rim),
        ("cross", (x, y) => Either(Bar(x, y, -0.5f, -0.5f, 0.5f, 0.5f, 0.17f), Bar(x, y, -0.5f, 0.5f, 0.5f, -0.5f, 0.17f)), Rim),
        ("danger", (x, y) => Either(Bar(x, y, 0f, 0.6f, 0f, -0.1f, 0.19f), Circle(x, y, 0f, -0.58f, 0.2f)), Rim),
        ("question", (x, y) => Either(Hook(x, y), Bar(x, y, 0f, -0.04f, 0f, -0.2f, 0.12f), Circle(x, y, 0f, -0.62f, 0.15f)), Rim),
        ("house", (x, y) => Without(Either(Area(x, y, -0.78f, 0.02f, 0f, 0.72f, 0.78f, 0.02f), Rect(x, y, 0f, -0.32f, 0.52f, 0.36f)), Rect(x, y, 0f, -0.44f, 0.14f, 0.24f)), Rim),
        ("flag", (x, y) => Either(Bar(x, y, -0.42f, 0.7f, -0.42f, -0.72f, 0.08f), Area(x, y, -0.42f, 0.7f, 0.66f, 0.34f, -0.42f, -0.02f)), Rim),
        ("skull", (x, y) => Without(Either(Circle(x, y, 0f, 0.16f, 0.58f), Rect(x, y, 0f, -0.48f, 0.3f, 0.24f)), Circle(x, y, -0.24f, 0.1f, 0.16f), Circle(x, y, 0.24f, 0.1f, 0.16f), Rect(x, y, -0.1f, -0.62f, 0.03f, 0.12f), Rect(x, y, 0.1f, -0.62f, 0.03f, 0.12f)), Rim),
        ("cave", (x, y) => Without(Either(Both(Circle(x, y, 0f, -0.56f, 0.8f), Rect(x, y, 0f, 0f, 0.8f, 0.56f)), Area(x, y, -0.5f, 0f, -0.14f, 0.56f, 0.24f, 0.1f)), Circle(x, y, 0f, -0.24f, 0.28f), Rect(x, y, 0f, -0.42f, 0.28f, 0.2f)), Rim),
        ("tree", (x, y) => Either(Area(x, y, -0.42f, 0.16f, 0f, 0.8f, 0.42f, 0.16f), Area(x, y, -0.6f, -0.38f, 0f, 0.42f, 0.6f, -0.38f), Rect(x, y, 0f, -0.55f, 0.11f, 0.22f)), Rim),
        ("water", (x, y) => Either(Circle(x, y, 0f, -0.2f, 0.5f), Area(x, y, -0.46f, -0.02f, 0f, 0.78f, 0.46f, -0.02f)), Rim),
        ("chest", (x, y) => Without(Either(Rect(x, y, 0f, -0.22f, 0.64f, 0.34f), Both(Circle(x, y, 0f, -0.05f, 0.66f), Rect(x, y, 0f, 0.42f, 0.64f, 0.24f))), Rect(x, y, 0f, 0.15f, 0.7f, 0.04f), Circle(x, y, 0f, -0.08f, 0.11f)), Rim),
        // From here on for the mod itself.
        ("player", (x, y) => Area(x, y, -0.52f, -0.62f, 0f, 0.74f, 0.52f, -0.62f, 0f, -0.34f), Rim),
        ("plain", (_, _) => -1f, ToolRim),
        ("tool-move", (x, y) => Either(Bar(x, y, -0.5f, 0f, 0.5f, 0f, 0.07f), Bar(x, y, 0f, -0.5f, 0f, 0.5f, 0.07f), Area(x, y, 0.45f, 0.22f, 0.78f, 0f, 0.45f, -0.22f), Area(x, y, -0.45f, 0.22f, -0.78f, 0f, -0.45f, -0.22f), Area(x, y, 0.22f, 0.45f, 0f, 0.78f, -0.22f, 0.45f), Area(x, y, 0.22f, -0.45f, 0f, -0.78f, -0.22f, -0.45f)), ToolRim),
        ("tool-text", (x, y) => Either(Rect(x, y, 0f, 0.52f, 0.56f, 0.12f), Rect(x, y, 0f, -0.06f, 0.12f, 0.6f)), ToolRim),
        ("tool-pen", (x, y) => Either(Bar(x, y, 0.5f, 0.5f, -0.2f, -0.2f, 0.18f), Area(x, y, -0.36f, -0.1f, -0.1f, -0.36f, -0.68f, -0.68f)), ToolRim),
        ("tool-erase", (x, y) => Without(Either(Bar(x, y, -0.28f, -0.2f, 0.3f, 0.3f, 0.3f), Bar(x, y, -0.6f, -0.62f, 0.6f, -0.62f, 0.06f)), Bar(x, y, -0.32f, 0.26f, 0.16f, -0.32f, 0.04f)), ToolRim),
        ("tool-undo", (x, y) => Either(Open(x, y), Area(x, y, -0.8f, -0.02f, -0.08f, -0.02f, -0.44f, -0.48f)), ToolRim),
        ("round", (x, y) => Circle(x, y, 0f, 0f, 0.98f), ToolRim),
        ("cursor", (x, y) => Either(Area(x, y, -0.7f, 0.86f, -0.7f, -0.5f, -0.38f, -0.2f, 0.24f, -0.12f), Bar(x, y, -0.34f, -0.1f, -0.08f, -0.68f, 0.1f)), Rim),
        ("hand", (x, y) => Either(Rect(x, y, 0.04f, -0.34f, 0.32f, 0.3f), Bar(x, y, -0.2f, -0.1f, -0.24f, 0.44f, 0.1f), Bar(x, y, 0.02f, -0.1f, 0.02f, 0.62f, 0.1f), Bar(x, y, 0.24f, -0.1f, 0.28f, 0.46f, 0.1f), Bar(x, y, -0.24f, -0.42f, -0.6f, -0.02f, 0.11f)), Rim),
        ("camp", (x, y) => Without(Either(Area(x, y, -0.74f, -0.6f, 0f, 0.56f, 0.74f, -0.6f), Bar(x, y, 0f, 0.4f, -0.18f, 0.74f, 0.06f), Bar(x, y, 0f, 0.4f, 0.18f, 0.74f, 0.06f)), Area(x, y, -0.2f, -0.62f, 0f, -0.02f, 0.2f, -0.62f)), Rim),
        ("help", (x, y) => Either(Rect(x, y, 0f, 0f, 0.22f, 0.64f), Rect(x, y, 0f, 0f, 0.64f, 0.22f)), Rim),
        ("horn", (x, y) => Either(Bar(x, y, -0.7f, 0.5f, -0.62f, 0.14f, 0.07f), Bar(x, y, -0.62f, 0.14f, -0.4f, -0.18f, 0.11f), Bar(x, y, -0.4f, -0.18f, -0.06f, -0.34f, 0.16f), Bar(x, y, -0.06f, -0.34f, 0.24f, -0.24f, 0.21f), Area(x, y, 0.1f, -0.03f, 0.36f, -0.42f, 0.84f, -0.12f, 0.3f, 0.56f)), Rim),
        ("bag", (x, y) => Either(Circle(x, y, 0f, -0.28f, 0.48f), Area(x, y, -0.4f, -0.05f, -0.16f, 0.34f, 0.16f, 0.34f, 0.4f, -0.05f), Bar(x, y, -0.2f, 0.36f, 0.2f, 0.36f, 0.07f), Area(x, y, -0.14f, 0.4f, -0.34f, 0.74f, 0.34f, 0.74f, 0.14f, 0.4f)), Rim),
    };

    private static float[] StarPoints { get; } = Enumerable.Range(0, 10).SelectMany(i =>
    {
        var (angle, far) = (MathF.PI * (0.5f + i / 5f), i % 2 == 0 ? 0.8f : 0.34f);
        return new[] { MathF.Cos(angle) * far, MathF.Sin(angle) * far };
    }).ToArray();

    public static IReadOnlyList<string> Names { get; } = All.Select(s => s.Name).ToList();

    public static int Find(string name) => ((List<string>)Names).FindIndex(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>All of them in one picture, RGBA, the lowest row first, as the game's engine wants it.</summary>
    public static byte[] Picture()
    {
        const int wide = Cell * Columns;
        var picture = new byte[wide * Cell * Rows * 4];
        Parallel.For(0, All.Length, number =>
        {
            var (_, shape, rim) = All[number];
            var (left, bottom) = Corner(number);
            for (var row = 0; row < Cell; row++)
            {
                for (var column = 0; column < Cell; column++)
                {
                    var far = shape((column + 0.5f) / Cell * 2f - 1f, (row + 0.5f) / Cell * 2f - 1f);
                    var light = (byte)(255f * Cover(far));
                    var at = ((bottom + row) * wide + left + column) * 4;
                    // Without a rim the edge has to stay white, or it would get a grey seam.
                    picture[at] = picture[at + 1] = picture[at + 2] = rim > 0f ? light : (byte)255;
                    picture[at + 3] = (byte)(255f * Cover(far - rim));
                }
            }
        });
        return picture;
    }

    /// <summary>Of a symbol's square in the picture, in pixels from the lower left.</summary>
    public static (int Left, int Bottom) Corner(int number) => (number % Columns * Cell, number / Columns * Cell);

    /// <summary>Half a pixel around the edge is half covered: smooth edges.</summary>
    private static float Cover(float far) => Math.Clamp(0.5f - far * Cell / 2f, 0f, 1f);

    private static float Circle(float x, float y, float cx, float cy, float radius) => MathF.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - radius;

    private static float Bar(float x, float y, float ax, float ay, float bx, float by, float radius) => Strokes.Distance(x, y, ax, ay, bx, by) - radius;

    private static float Rect(float x, float y, float cx, float cy, float halfWidth, float halfHeight)
    {
        var (dx, dy) = (MathF.Abs(x - cx) - halfWidth, MathF.Abs(y - cy) - halfHeight);
        var (ox, oy) = (MathF.Max(dx, 0f), MathF.Max(dy, 0f));
        return MathF.Sqrt(ox * ox + oy * oy) + MathF.Min(MathF.Max(dx, dy), 0f);
    }

    /// <summary>The bow of a question mark: a ring, open at the lower left.</summary>
    private static float Hook(float x, float y)
    {
        var ring = MathF.Abs(Circle(x, y, 0f, 0.32f, 0.34f)) - 0.12f;
        return x < 0f && y < 0.32f ? MathF.Min(Circle(x, y, -0.34f, 0.32f, 0.12f), Circle(x, y, 0f, -0.02f, 0.12f)) : ring;
    }

    /// <summary>A round arrow without its head: a ring that lacks the lower left quarter.</summary>
    private static float Open(float x, float y) => x < 0.05f && y < -0.02f ? Circle(x, y, 0.05f, -0.48f, 0.1f) : MathF.Abs(Circle(x, y, 0.05f, -0.02f, 0.46f)) - 0.1f;

    /// <summary>Any area with straight edges, its corners as x, y, x, y...</summary>
    private static float Area(float x, float y, params float[] corners)
    {
        var (nearest, inside) = (float.MaxValue, false);
        for (int i = 0, j = corners.Length - 2; i < corners.Length; j = i, i += 2)
        {
            var (ax, ay, bx, by) = (corners[i], corners[i + 1], corners[j], corners[j + 1]);
            nearest = MathF.Min(nearest, Strokes.Distance(x, y, ax, ay, bx, by));
            if (ay > y != by > y && x < (bx - ax) * (y - ay) / (by - ay) + ax)
                inside = !inside;
        }

        return inside ? -nearest : nearest;
    }

    private static float Either(params float[] far) => far.Min();
    private static float Both(float a, float b) => MathF.Max(a, b);
    private static float Without(float from, params float[] holes) => holes.Aggregate(from, (far, hole) => MathF.Max(far, -hole));
}
