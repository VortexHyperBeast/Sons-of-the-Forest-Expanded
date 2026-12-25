using System.Numerics;

namespace ExpandedMenus.Storm;

/// <summary>Which picture is laid over the triangles of a layer.</summary>
public enum Paint
{
    Plain,
    Cloud,
    Glow,
}

/// <summary>
/// Triangles in the plane of the screen: x to the right, y up, the height of the screen is 1 and 0,0 its middle. The arrays keep
/// their size, so nothing is made anew for each frame. What is not used is folded away to nothing.
/// </summary>
public sealed class Layer
{
    public readonly string Name;
    public readonly Paint Paint;
    public readonly Vector3[] At;
    public readonly Vector2[] Uv;
    public readonly uint[] Tint;
    public readonly int[] Corners;

    /// <summary>The corners never change, only where they are: the mesh keeps them.</summary>
    public readonly bool Fixed;

    public int Points, Used;

    public Layer(string name, Paint paint, int points, int corners, bool fixedCorners = false)
    {
        if (corners % 3 != 0)
            throw new ArgumentException($"{name}: three corners for each triangle");
        Name = name;
        Paint = paint;
        Fixed = fixedCorners;
        At = new Vector3[points];
        Uv = new Vector2[points];
        Tint = new uint[points];
        Corners = new int[corners];
    }

    public void Start()
    {
        Points = 0;
        Used = 0;
    }

    /// <summary>Takes the rest of the corners away: a mesh with the same size every time is cheaper than a new one.</summary>
    public void End()
    {
        if (!Fixed)
            Array.Clear(Corners, Used, Corners.Length - Used);
    }

    public int Point(Vector2 at, uint tint, Vector2 uv = default)
    {
        if (Points == At.Length)
            return Points - 1;
        At[Points] = new Vector3(at, 0);
        Tint[Points] = tint;
        Uv[Points] = uv;
        return Points++;
    }

    public void Triangle(int a, int b, int c)
    {
        if (Used + 3 > Corners.Length)
            return;
        Corners[Used++] = a;
        Corners[Used++] = b;
        Corners[Used++] = c;
    }

    public void Quad(int a, int b, int c, int d)
    {
        Triangle(a, b, c);
        Triangle(a, c, d);
    }

    /// <summary>A picture with its middle at a place.</summary>
    public void Spot(Vector2 middle, float wide, float high, uint tint)
    {
        var a = Point(middle + new Vector2(-wide, -high), tint, new Vector2(0, 0));
        var b = Point(middle + new Vector2(-wide, high), tint, new Vector2(0, 1));
        var c = Point(middle + new Vector2(wide, high), tint, new Vector2(1, 1));
        var d = Point(middle + new Vector2(wide, -high), tint, new Vector2(1, 0));
        Quad(a, b, c, d);
    }

    /// <summary>A line that is as wide as asked at both ends and soft at its long sides.</summary>
    public void Line(Vector2 from, Vector2 to, float wideFrom, float wideTo, uint tintFrom, uint tintTo, float soft)
    {
        var along = to - from;
        var length = along.Length();
        if (length < 1e-6f)
            return;
        var side = new Vector2(-along.Y, along.X) / length;
        var clearFrom = tintFrom & 0xFFFFFF;
        var clearTo = tintTo & 0xFFFFFF;
        var a = Point(from + side * (wideFrom + soft), clearFrom);
        var b = Point(from + side * wideFrom, tintFrom);
        var c = Point(from - side * wideFrom, tintFrom);
        var d = Point(from - side * (wideFrom + soft), clearFrom);
        var e = Point(to + side * (wideTo + soft), clearTo);
        var f = Point(to + side * wideTo, tintTo);
        var g = Point(to - side * wideTo, tintTo);
        var h = Point(to - side * (wideTo + soft), clearTo);
        Quad(a, e, f, b);
        Quad(b, f, g, c);
        Quad(c, g, h, d);
    }
}

/// <summary>Colours as Unity keeps them in a Color32: red in the lowest byte.</summary>
public static class Tints
{
    public static uint Of(Vector3 c, float alpha = 1) => Byte(c.X) | Byte(c.Y) << 8 | Byte(c.Z) << 16 | Byte(alpha) << 24;

    private static uint Byte(float v) => v <= 0 ? 0 : v >= 1 ? 255 : (uint)(v * 255 + 0.5f);
}
