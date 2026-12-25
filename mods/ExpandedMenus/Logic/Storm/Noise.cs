namespace ExpandedMenus.Storm;

/// <summary>Numbers that look random but are the same every time, and the two pictures made of them.</summary>
public static class Noise
{
    public const int Size = 256;

    public static float Of(int a, int b = 0)
    {
        var h = (uint)(a * 374761393 + b * 668265263);
        h = (h ^ h >> 13) * 1274126177;
        h ^= h >> 16;
        return (h & 0xFFFFFF) / 16777216f;
    }

    /// <summary>Smooth noise that repeats after "every" steps.</summary>
    private static float Smooth(float x, float y, int every, int seed)
    {
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        float At(int i, int j) => Of((i % every + every) % every + seed * 131, (j % every + every) % every);
        var low = At(xi, yi) + (At(xi + 1, yi) - At(xi, yi)) * fx;
        var high = At(xi, yi + 1) + (At(xi + 1, yi + 1) - At(xi, yi + 1)) * fx;
        return low + (high - low) * fy;
    }

    public static float Layered(float x, float y, int every, int seed, int layers)
    {
        float sum = 0, part = 0.5f, all = 0;
        for (var i = 0; i < layers; i++)
        {
            sum += part * Smooth(x, y, every, seed + i);
            all += part;
            part *= 0.5f;
            x *= 2;
            y *= 2;
            every *= 2;
        }
        return sum / all;
    }

    private const int FieldSize = 256, Cells = 32;
    private static readonly float[] Field = MakeField();

    /// <summary>After this many units the pattern of <see cref="Rough"/> is back where it was, at each scale used for the sea.</summary>
    public const double Repeats = 3200;

    private static float[] MakeField()
    {
        var made = new float[FieldSize * FieldSize];
        for (var y = 0; y < FieldSize; y++)
        for (var x = 0; x < FieldSize; x++)
            made[y * FieldSize + x] = Layered(x * (float)Cells / FieldSize, y * (float)Cells / FieldSize, Cells, 3, 3);
        return made;
    }

    /// <summary>Smooth noise, 0 to 1, read from a table: quick enough for every point of the sea.</summary>
    public static float Rough(float x, float y)
    {
        x *= FieldSize / (float)Cells;
        y *= FieldSize / (float)Cells;
        float left = MathF.Floor(x), low = MathF.Floor(y);
        float fx = x - left, fy = y - low;
        int xi = (int)left, yi = (int)low;
        float At(int i, int j) => Field[(j & FieldSize - 1) * FieldSize + (i & FieldSize - 1)];
        var under = At(xi, yi) + (At(xi + 1, yi) - At(xi, yi)) * fx;
        var over = At(xi, yi + 1) + (At(xi + 1, yi + 1) - At(xi, yi + 1)) * fx;
        return under + (over - under) * fy;
    }

    /// <summary>How thick the clouds are, 0 to 255. Fits to itself at the edges.</summary>
    public static byte[] Cloud()
    {
        var made = new byte[Size * Size];
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            float u = x / (float)Size * 5, v = y / (float)Size * 5;
            // Bent by another noise, so that it looks torn by the wind.
            var bend = Layered(u, v, 5, 7, 3) - 0.5f;
            var n = Layered(u + bend * 1.6f, v + bend * 1.1f, 5, 1, 6);
            n = Math.Clamp((n - 0.34f) / 0.36f, 0, 1);
            made[y * Size + x] = (byte)(255 * n * n * (3 - 2 * n));
        }
        return made;
    }

    /// <summary>A soft round light.</summary>
    public static byte[] Glow(int size)
    {
        var made = new byte[size * size];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            float dx = (x + 0.5f) / size * 2 - 1, dy = (y + 0.5f) / size * 2 - 1;
            var d = dx * dx + dy * dy;
            made[y * size + x] = (byte)(255 * Math.Clamp((MathF.Exp(-d * 5) - MathF.Exp(-5)) / (1 - MathF.Exp(-5)), 0, 1));
        }
        return made;
    }
}
