using System.Numerics;

namespace ExpandedMenus.Storm;

/// <summary>What a part is made of.</summary>
public enum Stuff
{
    Body,
    Stripe,
    Glass,
    Dark,
}

/// <summary>
/// A rescue helicopter, built here from cross sections, tubes and plates: no file of the game or of anybody else is used. The nose
/// points to z, y is up, in metres, and the main rotor turns above 0,0,0.
/// </summary>
public sealed class HelicopterModel
{
    public readonly struct Face
    {
        public readonly int A, B, C;
        public readonly Stuff Stuff;

        public Face(int a, int b, int c, Stuff stuff)
        {
            A = a;
            B = b;
            C = c;
            Stuff = stuff;
        }
    }

    public const float RotorHigh = 3.0f, RotorRadius = 5.6f;
    public static readonly Vector3 Lamp = new(0, -0.32f, 2.7f);
    public static readonly Vector3 LeftLight = new(-1.12f, 1.62f, -6.1f), RightLight = new(1.12f, 1.62f, -6.1f), TailLight = new(0, 3.12f, -8.35f), Beacon = new(0, -0.2f, 0.4f);

    public readonly List<Vector3> Points = new();
    public readonly List<Vector3> Normals = new();
    public readonly List<Face> Faces = new();

    /// <summary>For each side of each face the face next to it, or -1.</summary>
    public readonly int[] Beside;

    private readonly record struct Cut(float Z, float Half, float Low, float High, float Square);

    public HelicopterModel()
    {
        Hull(new Cut[]
        {
            new(3.95f, 0.06f, 0.5f, 0.62f, 2), new(3.8f, 0.36f, 0.27f, 0.86f, 2.1f), new(3.45f, 0.64f, 0.08f, 1.2f, 2.2f), new(2.9f, 0.86f, -0.05f, 1.62f, 2.4f),
            new(2.2f, 0.98f, -0.12f, 1.93f, 2.6f), new(1.4f, 1.03f, -0.14f, 2.06f, 2.8f), new(0, 1.04f, -0.14f, 2.1f, 2.8f), new(-1, 1.0f, -0.06f, 2.1f, 2.7f),
            new(-1.8f, 0.84f, 0.26f, 2.08f, 2.4f), new(-2.6f, 0.52f, 0.82f, 1.98f, 2.2f), new(-3.4f, 0.33f, 1.13f, 1.86f, 2.1f), new(-5, 0.25f, 1.28f, 1.8f, 2),
            new(-7, 0.18f, 1.4f, 1.78f, 2), new(-7.9f, 0.12f, 1.48f, 1.78f, 2),
        }, 64, 36, (z, turn) =>
        {
            // The turn goes around the hull, 0 = the right side, a quarter = the roof.
            var side = MathF.Abs(turn - 0.25f) * 360;
            if (z is > 2.12f and < 3.62f && side < 78 && !(side < 4))
                return Stuff.Glass;
            if ((z is > 1.02f and < 1.95f || z is > 0.0f and < 0.88f || z is > -0.95f and < -0.14f) && side is > 50 and < 82)
                return Stuff.Glass;
            return turn is > 0.972f or > 0.5f and < 0.528f && z is > -7.6f and < 3.4f ? Stuff.Stripe : Stuff.Body;
        });
        // The engines on the roof.
        Hull(new Cut[]
        {
            new(1.3f, 0.12f, 1.95f, 2.1f, 2), new(1.05f, 0.46f, 1.9f, 2.32f, 2.2f), new(0.4f, 0.62f, 1.9f, 2.55f, 2.4f), new(-0.9f, 0.64f, 1.85f, 2.6f, 2.4f),
            new(-2, 0.5f, 1.8f, 2.44f, 2.2f), new(-2.9f, 0.16f, 1.8f, 2.05f, 2),
        }, 22, 22, (_, _) => Stuff.Body);
        Tube(new Vector3(0.42f, 2.2f, -1.7f), new Vector3(0.5f, 2.34f, -2.45f), 0.17f, 0.17f, 10);
        Tube(new Vector3(-0.42f, 2.2f, -1.7f), new Vector3(-0.5f, 2.34f, -2.45f), 0.17f, 0.17f, 10);
        // Mast and hub.
        Tube(new Vector3(0, 2.4f, 0), new Vector3(0, RotorHigh + 0.04f, 0), 0.13f, 0.1f, 10);
        Tube(new Vector3(0, RotorHigh - 0.1f, 0), new Vector3(0, RotorHigh + 0.1f, 0), 0.34f, 0.26f, 12);
        // Fin, with the ring of the tail rotor in it, and the small wings at the tail.
        Plate(Stuff.Body, 0.09f, new(0, 1.6f, -7.0f), new(0, 3.1f, -8.2f), new(0, 3.1f, -8.7f), new(0, 2.2f, -8.85f), new(0, 1.05f, -8.55f), new(0, 0.95f, -8.05f));
        Ring(new Vector3(0, 1.95f, -8.2f), 0.47f, 0.1f);
        Plate(Stuff.Body, 0.05f, new(-1.1f, 1.62f, -5.95f), new(1.1f, 1.62f, -5.95f), new(1.1f, 1.62f, -6.4f), new(-1.1f, 1.62f, -6.4f));
        foreach (var x in new[] { -1.1f, 1.1f })
            Plate(Stuff.Stripe, 0.04f, new(x, 1.25f, -6.1f), new(x, 2.05f, -6.25f), new(x, 2.05f, -6.65f), new(x, 1.25f, -6.6f));
        // Skids.
        foreach (var x in new[] { -1.12f, 1.12f })
        {
            Tube(new(x, -0.92f, -1.7f), new(x, -0.92f, 2.3f), 0.055f, 0.055f, 8);
            Tube(new(x, -0.92f, 2.3f), new(x, -0.62f, 2.95f), 0.055f, 0.04f, 8);
            foreach (var z in new[] { -0.9f, 1.6f })
                Tube(new(x * 0.35f, -0.1f, z), new(x, -0.9f, z), 0.05f, 0.05f, 8);
        }
        // The search light.
        Tube(Lamp + new Vector3(0, 0.06f, -0.3f), Lamp, 0.12f, 0.17f, 12);
        Beside = Neighbours();
    }

    private void Hull(Cut[] cuts, int rings, int around, Func<float, float, Stuff> stuff)
    {
        var first = Points.Count;
        float from = cuts[0].Z, to = cuts[^1].Z;
        var zs = new float[rings + 1];
        for (var r = 0; r <= rings; r++)
        {
            // More rings at the nose, where it is most bent.
            var k = r / (float)rings;
            zs[r] = from + (to - from) * MathF.Pow(k, 1.35f);
            var c = Between(cuts, zs[r]);
            for (var s = 0; s < around; s++)
            {
                var (sin, cos) = MathF.SinCos(s * MathF.Tau / around);
                float Bent(float v) => MathF.Sign(v) * MathF.Pow(MathF.Abs(v), 2 / c.Square);
                Points.Add(new Vector3(c.Half * Bent(cos), (c.Low + c.High) / 2 + (c.High - c.Low) / 2 * Bent(sin), zs[r]));
            }
        }
        var faces = Faces.Count;
        for (var r = 0; r < rings; r++)
        for (var s = 0; s < around; s++)
        {
            int a = first + r * around + s, b = first + r * around + (s + 1) % around, c = a + around, d = b + around;
            var what = stuff((zs[r] + zs[r + 1]) / 2, (s + 0.5f) / around);
            Faces.Add(new Face(a, d, b, what));
            Faces.Add(new Face(a, c, d, what));
        }
        Cap(first, around, true);
        Cap(first + rings * around, around, false);
        Smooth(first, faces);
    }

    private static Cut Between(Cut[] cuts, float z)
    {
        var i = 0;
        while (i < cuts.Length - 2 && z < cuts[i + 1].Z)
            i++;
        Cut a = cuts[Math.Max(0, i - 1)], b = cuts[i], c = cuts[i + 1], d = cuts[Math.Min(cuts.Length - 1, i + 2)];
        var k = Math.Clamp((b.Z - z) / (b.Z - c.Z), 0, 1);
        // Smooth through all cuts, and never beyond the two next to it.
        float Curve(float va, float vb, float vc, float vd)
        {
            var into = (vc - va) / (a.Z - c.Z + 1e-6f) * (b.Z - c.Z);
            var outOf = (vd - vb) / (b.Z - d.Z + 1e-6f) * (b.Z - c.Z);
            var v = (2 * k * k * k - 3 * k * k + 1) * vb + (k * k * k - 2 * k * k + k) * into + (3 * k * k - 2 * k * k * k) * vc + (k * k * k - k * k) * outOf;
            return Math.Clamp(v, MathF.Min(vb, vc), MathF.Max(vb, vc));
        }

        return new Cut(z, Curve(a.Half, b.Half, c.Half, d.Half), Curve(a.Low, b.Low, c.Low, d.Low), Curve(a.High, b.High, c.High, d.High), Curve(a.Square, b.Square, c.Square, d.Square));
    }

    private void Cap(int first, int around, bool front)
    {
        for (var s = 1; s < around - 1; s++)
            Faces.Add(front ? new Face(first, first + s, first + s + 1, Stuff.Body) : new Face(first, first + s + 1, first + s, Stuff.Body));
    }

    private void Tube(Vector3 from, Vector3 to, float wideFrom, float wideTo, int around)
    {
        var first = Points.Count;
        var way = Vector3.Normalize(to - from);
        var side = Vector3.Normalize(Vector3.Cross(MathF.Abs(way.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY, way));
        var other = Vector3.Cross(way, side);
        for (var end = 0; end < 2; end++)
        for (var s = 0; s < around; s++)
        {
            var (sin, cos) = MathF.SinCos(s * MathF.Tau / around);
            Points.Add((end == 0 ? from : to) + (side * cos + other * sin) * (end == 0 ? wideFrom : wideTo));
        }
        var faces = Faces.Count;
        for (var s = 0; s < around; s++)
        {
            int a = first + s, b = first + (s + 1) % around, c = a + around, d = b + around;
            Faces.Add(new Face(a, b, d, Stuff.Dark));
            Faces.Add(new Face(a, d, c, Stuff.Dark));
        }
        Smooth(first, faces);
        for (var s = 1; s < around - 1; s++)
        {
            Faces.Add(new Face(first, first + s + 1, first + s, Stuff.Dark));
            Faces.Add(new Face(first + around, first + around + s, first + around + s + 1, Stuff.Dark));
        }
    }

    /// <summary>A flat plate. Its corners have to go around it without a dent.</summary>
    private void Plate(Stuff stuff, float thick, params Vector3[] edge)
    {
        var flat = Vector3.Normalize(Vector3.Cross(edge[1] - edge[0], edge[2] - edge[0]));
        var middle = edge.Aggregate((a, b) => a + b) / edge.Length;
        var first = Points.Count;
        foreach (var way in new[] { flat, -flat })
        foreach (var p in edge)
        {
            Points.Add(p + way * thick / 2);
            Normals.Add(Vector3.Normalize(way + Vector3.Normalize(p - middle) * 0.35f));
        }
        var n = edge.Length;
        for (var i = 1; i < n - 1; i++)
        {
            Faces.Add(new Face(first, first + i, first + i + 1, stuff));
            Faces.Add(new Face(first + n, first + n + i + 1, first + n + i, stuff));
        }
        for (var i = 0; i < n; i++)
        {
            int a = first + i, b = first + (i + 1) % n;
            Faces.Add(new Face(a, a + n, b + n, stuff));
            Faces.Add(new Face(a, b + n, b, stuff));
        }
    }

    /// <summary>The dark opening of the tail rotor, on both sides of the fin.</summary>
    private void Ring(Vector3 middle, float radius, float wide)
    {
        foreach (var x in new[] { wide / 2, -wide / 2 })
        {
            var first = Points.Count;
            const int around = 20;
            for (var s = 0; s < around; s++)
            {
                var (sin, cos) = MathF.SinCos(s * MathF.Tau / around);
                Points.Add(middle + new Vector3(x, sin * radius, cos * radius));
                Normals.Add(new Vector3(MathF.Sign(x), 0, 0));
            }
            for (var s = 1; s < around - 1; s++)
                Faces.Add(x < 0 ? new Face(first, first + s, first + s + 1, Stuff.Dark) : new Face(first, first + s + 1, first + s, Stuff.Dark));
        }
    }

    private void Smooth(int first, int firstFace)
    {
        var sums = new Vector3[Points.Count - first];
        for (var i = firstFace; i < Faces.Count; i++)
        {
            var f = Faces[i];
            var n = Vector3.Cross(Points[f.B] - Points[f.A], Points[f.C] - Points[f.A]);
            sums[f.A - first] += n;
            sums[f.B - first] += n;
            sums[f.C - first] += n;
        }
        foreach (var n in sums)
            Normals.Add(n.LengthSquared() > 0 ? Vector3.Normalize(n) : Vector3.UnitZ);
    }

    private int[] Neighbours()
    {
        var seen = new Dictionary<(int, int), int>();
        var beside = new int[Faces.Count * 3];
        Array.Fill(beside, -1);
        for (var i = 0; i < Faces.Count; i++)
        {
            var f = Faces[i];
            for (var side = 0; side < 3; side++)
            {
                var (from, to) = Side(f, side);
                if (seen.Remove((to, from), out var other))
                {
                    beside[i * 3 + side] = other / 3;
                    beside[other] = i;
                }
                else
                    seen[(from, to)] = i * 3 + side;
            }
        }
        return beside;
    }

    public static (int From, int To) Side(Face f, int side) => side == 0 ? (f.A, f.B) : side == 1 ? (f.B, f.C) : (f.C, f.A);
}
