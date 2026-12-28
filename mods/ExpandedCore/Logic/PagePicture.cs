namespace ExpandedCore;

/// <summary>The page of the cargo cart in the blueprint book: a pencil drawing on old paper, made of nothing but numbers.</summary>
public static class PagePicture
{
    private readonly record struct Spot(float X, float Y, float Z);

    /// <returns>Four bytes per point (red, green, blue, opaque), the lowest row first.</returns>
    public static byte[] Draw(int width, int height)
    {
        var paper = new byte[width * height * 4];
        var random = new Random(7);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                // Darker to the edges, with a little grain.
                var (fromX, fromY) = (x / (float)width * 2f - 1f, y / (float)height * 2f - 1f);
                var light = 1f - 0.1f * (fromX * fromX * fromX * fromX + fromY * fromY * fromY * fromY) - random.Next(100) * 0.0004f;
                var at = (y * width + x) * 4;
                (paper[at], paper[at + 1], paper[at + 2], paper[at + 3]) = ((byte)(214 * light), (byte)(200 * light), (byte)(170 * light), 255);
            }
        }

        var scale = Math.Min(width, height) * 0.23f;
        foreach (var (from, to) in Lines())
        {
            var (x1, y1) = Seen(from);
            var (x2, y2) = Seen(to);
            Pencil(paper, width, height, width / 2f + x1 * scale, height * 0.62f + y1 * scale, width / 2f + x2 * scale, height * 0.62f + y2 * scale, Math.Max(1f, scale * 0.012f));
        }

        return paper;
    }

    /// <summary>From the front right and a little above.</summary>
    private static (float X, float Y) Seen(Spot spot) => (spot.Z * 0.87f + spot.X * 0.5f, spot.Y + spot.Z * 0.22f - spot.X * 0.3f);

    private static IEnumerable<(Spot From, Spot To)> Lines()
    {
        // The two runners, bent up at the front, and the handles.
        foreach (var side in new[] { -0.55f, 0.55f })
        {
            yield return (new Spot(side, 0f, -1.2f), new Spot(side, 0f, 1.1f));
            yield return (new Spot(side, 0f, 1.1f), new Spot(side, 0.3f, 1.45f));
            yield return (new Spot(side, 0.08f, -1.2f), new Spot(side, 0.08f, 1.1f));
            yield return (new Spot(side, 0.3f, -1.1f), new Spot(side, 0.75f, -1.6f));
            for (var post = -1f; post <= 1f; post += 1f)
                yield return (new Spot(side, 0.08f, post), new Spot(side, 0.3f, post));
        }

        yield return (new Spot(-0.55f, 0.75f, -1.6f), new Spot(0.55f, 0.75f, -1.6f));
        for (var beam = -1.1f; beam <= 1.11f; beam += 0.55f)
            yield return (new Spot(-0.55f, 0.3f, beam), new Spot(0.55f, 0.3f, beam));

        // Two crates of boards.
        foreach (var middle in new[] { -0.55f, 0.55f })
        {
            const float wide = 0.45f, half = 0.47f, low = 0.32f, high = 0.95f;
            for (var board = 0; board <= 4; board++)
            {
                var y = low + (high - low) * board / 4f;
                yield return (new Spot(wide, y, middle - half), new Spot(wide, y, middle + half));
                yield return (new Spot(wide, y, middle - half), new Spot(-wide, y, middle - half));
                var x = -wide + 2f * wide * board / 4f;
                yield return (new Spot(x, high, middle - half), new Spot(x, high, middle + half));
            }

            foreach (var (x, z) in new[] { (wide, -half), (wide, half), (-wide, -half) })
                yield return (new Spot(x, low, middle + z), new Spot(x, high, middle + z));
            yield return (new Spot(-wide, high, middle + half), new Spot(wide, high, middle + half));
        }
    }

    private static void Pencil(byte[] paper, int width, int height, float x1, float y1, float x2, float y2, float thick)
    {
        var length = MathF.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
        if (length < 0.01f)
            return;
        for (var y = (int)Math.Max(0f, Math.Min(y1, y2) - thick - 1f); y <= Math.Min(height - 1f, Math.Max(y1, y2) + thick + 1f); y++)
        {
            for (var x = (int)Math.Max(0f, Math.Min(x1, x2) - thick - 1f); x <= Math.Min(width - 1f, Math.Max(x1, x2) + thick + 1f); x++)
            {
                var along = Math.Clamp(((x - x1) * (x2 - x1) + (y - y1) * (y2 - y1)) / (length * length), 0f, 1f);
                var (dx, dy) = (x - x1 - along * (x2 - x1), y - y1 - along * (y2 - y1));
                var ink = Math.Clamp(thick + 0.5f - MathF.Sqrt(dx * dx + dy * dy), 0f, 1f) * 0.8f;
                var at = (y * width + x) * 4;
                for (var color = 0; ink > 0f && color < 3; color++)
                    paper[at + color] = (byte)(paper[at + color] * (1f - ink) + 45f * ink);
            }
        }
    }
}
