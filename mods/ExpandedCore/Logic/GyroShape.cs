using System.Numerics;

namespace ExpandedCore;

public enum GyroPaint { Metal, Wood, Rope, Tarp, Rubber, Tape, Copper }

/// <summary>What turns by itself.</summary>
public enum GyroPiece { Body, Rotor, Propeller }

/// <summary>Triangles for a mesh. The front of each is clockwise, as Unity wants it.</summary>
public sealed class ShapeMesh
{
    public readonly List<Vector3> Points = new();
    public readonly List<Vector3> Normals = new();
    public readonly List<int> Triangles = new();

    /// <summary>Pairs of points: the outline, for the drawing of what is not built yet.</summary>
    public readonly List<Vector3> Edges = new();

    internal void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
        Quad(a, b, c, d, normal, normal, normal, normal);
    }

    internal void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
    {
        var first = Points.Count;
        Points.AddRange(new[] { a, b, c, d });
        Normals.AddRange(new[] { na, nb, nc, nd });
        Triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
    }

    internal void Edge(Vector3 a, Vector3 b)
    {
        Edges.Add(a);
        Edges.Add(b);
    }
}

public sealed record GyroPart(GyroPiece Piece, GyroPaint Paint, ShapeMesh Mesh);

/// <summary>
/// The look of the gyrocopter: sticks, rope, tarp and scrap. The parts stand in the order in which it is built.
/// Zero is on the ground between the wheels, Z is ahead, in metres. Rotor and propeller turn around their own middle.
/// </summary>
public static class GyroShape
{
    public static readonly Vector3 RotorHub = new(0f, 2.95f, -0.5f);
    public static readonly Vector3 PropellerHub = new(0f, 1.35f, -1.52f);
    public const float RotorRadius = 3.7f;

    /// <summary>Where the riders sit, left and right.</summary>
    public static readonly Vector3 PilotSeat = new(-0.36f, 0.92f, 0.15f), PassengerSeat = new(0.36f, 0.92f, 0.15f);

    private static IReadOnlyList<GyroPart> _parts;
    public static IReadOnlyList<GyroPart> Parts => _parts ??= Make();

    /// <summary>One mesh of all parts with this paint, from one part of the way to another (0 to 1).</summary>
    public static ShapeMesh Join(GyroPiece piece, GyroPaint? paint, float from, float to)
    {
        var all = new ShapeMesh();
        var (first, last) = ((int)MathF.Round(from * Parts.Count), (int)MathF.Round(to * Parts.Count));
        foreach (var part in Parts.Take(last).Skip(first).Where(p => p.Piece == piece && (paint == null || p.Paint == paint)))
        {
            all.Triangles.AddRange(part.Mesh.Triangles.Select(t => t + all.Points.Count).ToList());
            all.Points.AddRange(part.Mesh.Points);
            all.Normals.AddRange(part.Mesh.Normals);
            all.Edges.AddRange(part.Mesh.Edges);
        }

        return all;
    }

    private static List<GyroPart> Make()
    {
        var parts = new List<GyroPart>();
        void Add(GyroPaint paint, ShapeMesh mesh, GyroPiece piece = GyroPiece.Body) => parts.Add(new GyroPart(piece, paint, mesh));
        void Pair(GyroPaint paint, Func<float, ShapeMesh> mesh)
        {
            Add(paint, mesh(-1f));
            Add(paint, mesh(1f));
        }

        // The frame of sticks.
        Pair(GyroPaint.Wood, s => Tube(new(s * 0.36f, 0.6f, -1.35f), new(s * 0.3f, 0.62f, 1.35f), 0.055f));
        Add(GyroPaint.Wood, Tube(new(-0.95f, 0.58f, -0.75f), new(0.95f, 0.58f, -0.75f), 0.05f));
        Add(GyroPaint.Wood, Tube(new(-0.95f, 0.58f, 0.75f), new(0.95f, 0.58f, 0.75f), 0.05f));
        Add(GyroPaint.Wood, Tube(new(-0.42f, 0.62f, 1.3f), new(0.42f, 0.62f, 1.3f), 0.045f));
        Pair(GyroPaint.Wood, s => Tube(new(s * 0.34f, 0.6f, -0.95f), new(s * 0.05f, 2.85f, -0.52f), 0.05f));
        Pair(GyroPaint.Wood, s => Tube(new(s * 0.34f, 0.62f, -0.1f), new(s * 0.05f, 2.8f, -0.48f), 0.045f));
        Pair(GyroPaint.Wood, s => Tube(new(s * 0.36f, 0.6f, -1.3f), new(s * 0.1f, 1.15f, -3.0f), 0.045f));
        Pair(GyroPaint.Wood, s => Tube(new(s * 0.14f, 1.95f, -0.75f), new(s * 0.06f, 1.35f, -3.0f), 0.035f));
        for (var i = 0; i < 5; i++)
        {
            var z = -0.05f + i * 0.27f;
            Add(GyroPaint.Wood, Tube(new(-0.66f, 0.68f, z), new(0.66f, 0.68f, z), 0.04f));
        }

        // Rope around the joints.
        foreach (var (x, y, z) in new[] { (0.36f, 0.6f, -0.75f), (0.32f, 0.6f, 0.75f), (0.06f, 2.75f, -0.5f), (0.33f, 0.64f, -0.92f) })
            Pair(GyroPaint.Rope, s => Tube(new(s * x - 0.08f, y, z), new(s * x + 0.08f, y, z), 0.075f));
        Pair(GyroPaint.Rope, s => Tube(new(s * 0.9f, 0.6f, -0.75f), new(s * 0.08f, 2.4f, -0.5f), 0.012f, 4));

        // Wheels and floats.
        Pair(GyroPaint.Tarp, s => Float(s * 0.95f));
        Pair(GyroPaint.Tape, s => Tube(new(s * 0.95f, 0.36f, -0.8f), new(s * 0.95f, 0.36f, -0.7f), 0.225f, 12));
        Pair(GyroPaint.Tape, s => Tube(new(s * 0.95f, 0.36f, 0.7f), new(s * 0.95f, 0.36f, 0.8f), 0.225f, 12));
        Pair(GyroPaint.Rubber, s => Tube(new(s * 1.2f, 0.28f, -0.55f), new(s * 1.32f, 0.28f, -0.55f), 0.28f, 14));
        Pair(GyroPaint.Metal, s => Tube(new(s * 0.9f, 0.28f, -0.55f), new(s * 1.35f, 0.28f, -0.55f), 0.05f));
        Add(GyroPaint.Rubber, Tube(new(-0.06f, 0.24f, 1.55f), new(0.06f, 0.24f, 1.55f), 0.24f, 14));
        Pair(GyroPaint.Metal, s => Tube(new(s * 0.1f, 0.24f, 1.55f), new(s * 0.1f, 0.64f, 1.3f), 0.025f));

        // Seats and controls.
        foreach (var seat in new[] { PilotSeat, PassengerSeat })
        {
            Add(GyroPaint.Tarp, Box(seat with { Y = seat.Y - 0.05f }, new(0.52f, 0.08f, 0.5f), 4f));
            Add(GyroPaint.Tarp, Box(seat + new Vector3(0f, 0.32f, -0.29f), new(0.5f, 0.62f, 0.07f), -12f));
        }

        Add(GyroPaint.Metal, Tube(new(-0.36f, 0.7f, 0.95f), new(-0.36f, 1.22f, 0.68f), 0.025f));
        Add(GyroPaint.Rubber, Tube(new(-0.55f, 1.23f, 0.67f), new(-0.17f, 1.23f, 0.67f), 0.028f));
        Add(GyroPaint.Metal, Tube(new(0f, 0.7f, 0.35f), new(0f, 1.05f, 0.42f), 0.02f));
        Add(GyroPaint.Rubber, Box(new(0f, 1.07f, 0.42f), new(0.05f, 0.09f, 0.05f), 0f));

        // The engine from scrap.
        Add(GyroPaint.Metal, Box(new(0f, 1.25f, -1.12f), new(0.5f, 0.42f, 0.5f), 0f));
        Pair(GyroPaint.Metal, s => Tube(new(s * 0.2f, 1.3f, -1.12f), new(s * 0.52f, 1.36f, -1.12f), 0.13f, 10));
        Pair(GyroPaint.Copper, s => Tube(new(s * 0.5f, 1.36f, -1.12f), new(s * 0.56f, 1.37f, -1.12f), 0.05f));
        Pair(GyroPaint.Copper, s => Tube(new(s * 0.55f, 1.37f, -1.12f), new(s * 0.12f, 1.5f, -0.92f), 0.015f, 4));
        Pair(GyroPaint.Metal, s => Tube(new(s * 0.36f, 1.2f, -1.12f), new(s * 0.3f, 0.95f, -1.75f), 0.045f));
        Add(GyroPaint.Metal, Tube(new(0f, 1.35f, -1.3f), new(0f, 1.35f, -1.56f), 0.05f));
        Add(GyroPaint.Metal, Box(new(0f, 0.8f, -0.85f), new(0.42f, 0.24f, 0.3f), 0f));
        Add(GyroPaint.Copper, Box(new(0f, 0.94f, -0.85f), new(0.34f, 0.05f, 0.22f), 0f));

        // Instrument board, with a tarp that keeps the wind off.
        Add(GyroPaint.Metal, Box(new(0f, 1.18f, 0.98f), new(0.9f, 0.22f, 0.06f), -15f));
        Pair(GyroPaint.Copper, s => Tube(new(s * 0.2f, 1.2f, 0.93f), new(s * 0.2f, 1.2f, 0.95f), 0.07f, 12));
        Add(GyroPaint.Tarp, Sheet(new(-0.5f, 0.66f, 1.5f), new(0.5f, 0.66f, 1.5f), new(0.55f, 1.42f, 1.02f), new(-0.55f, 1.42f, 1.02f), 0.02f));

        // The tail.
        Add(GyroPaint.Tarp, Sheet(new(-0.85f, 1.25f, -3.1f), new(0.85f, 1.25f, -3.1f), new(0.7f, 1.25f, -2.55f), new(-0.7f, 1.25f, -2.55f), 0.03f));
        Pair(GyroPaint.Tarp, s => Sheet(new(s * 0.8f, 0.95f, -3.15f), new(s * 0.8f, 0.95f, -2.6f), new(s * 0.8f, 1.75f, -2.75f), new(s * 0.8f, 1.85f, -3.2f), 0.03f));
        Add(GyroPaint.Tarp, Sheet(new(0f, 1.2f, -3.3f), new(0f, 1.2f, -2.6f), new(0f, 2.0f, -2.85f), new(0f, 2.1f, -3.35f), 0.03f));

        // Propeller and rotor, around their own middle.
        Add(GyroPaint.Metal, Tube(new(0f, 0f, -0.09f), new(0f, 0f, 0.05f), 0.09f, 10), GyroPiece.Propeller);
        foreach (var s in new[] { -1f, 1f })
            Add(GyroPaint.Wood, Sheet(new(0f, -0.05f * s, -0.04f), new(0f, 0.05f * s, 0f), new(s * 0.72f, 0.07f * s, 0f), new(s * 0.72f, -0.07f * s, -0.05f), 0.02f), GyroPiece.Propeller);
        Add(GyroPaint.Metal, Tube(new(0f, -0.14f, 0f), new(0f, 0.09f, 0f), 0.08f, 10), GyroPiece.Rotor);
        Add(GyroPaint.Metal, Box(Vector3.Zero, new(0.9f, 0.05f, 0.13f), 0f), GyroPiece.Rotor);
        foreach (var s in new[] { -1f, 1f })
        {
            Add(GyroPaint.Wood, Sheet(new(s * 0.35f, 0.01f, -0.11f * s), new(s * 0.35f, 0.03f, 0.11f * s), new(s * RotorRadius, 0.07f, 0.11f * s), new(s * RotorRadius, 0.05f, -0.11f * s), 0.03f), GyroPiece.Rotor);
            Add(GyroPaint.Tape, Box(new(s * (RotorRadius - 0.2f), 0.06f, 0f), new(0.12f, 0.05f, 0.24f), 0f), GyroPiece.Rotor);
        }

        return parts;
    }

    private static ShapeMesh Float(float x)
    {
        var mesh = new ShapeMesh();
        // Pointed at the front, a little up.
        var rings = new[] { (-1.45f, 0.4f, 0.08f), (-1.25f, 0.37f, 0.2f), (0.9f, 0.36f, 0.21f), (1.35f, 0.41f, 0.15f), (1.6f, 0.48f, 0.04f) };
        for (var i = 0; i + 1 < rings.Length; i++)
            Ring(mesh, new(x, rings[i].Item2, rings[i].Item1), rings[i].Item3, new(x, rings[i + 1].Item2, rings[i + 1].Item1), rings[i + 1].Item3, 12);
        Cap(mesh, new(x, rings[0].Item2, rings[0].Item1), -Vector3.UnitZ, rings[0].Item3, 12);
        Cap(mesh, new(x, rings[^1].Item2, rings[^1].Item1), Vector3.UnitZ, rings[^1].Item3, 12);
        return mesh;
    }

    private static ShapeMesh Tube(Vector3 from, Vector3 to, float radius, int sides = 8)
    {
        var mesh = new ShapeMesh();
        var along = Vector3.Normalize(to - from);
        Ring(mesh, from, radius, to, radius, sides);
        Cap(mesh, from, -along, radius, sides);
        Cap(mesh, to, along, radius, sides);
        return mesh;
    }

    private static (Vector3 A, Vector3 B) Across(Vector3 along)
    {
        var a = Vector3.Normalize(Vector3.Cross(along, Math.Abs(along.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY));
        return (a, Vector3.Cross(along, a));
    }

    private static void Ring(ShapeMesh mesh, Vector3 from, float fromRadius, Vector3 to, float toRadius, int sides)
    {
        var (a, b) = Across(Vector3.Normalize(to - from));
        Vector3 Out(int i)
        {
            var (sin, cos) = MathF.SinCos(i * 2f * MathF.PI / sides);
            return a * cos + b * sin;
        }

        for (var i = 0; i < sides; i++)
        {
            var (here, next) = (Out(i), Out(i + 1));
            mesh.Quad(from + here * fromRadius, from + next * fromRadius, to + next * toRadius, to + here * toRadius, here, next, next, here);
            if (i % (sides / 4) == 0)
                mesh.Edge(from + here * fromRadius, to + here * toRadius);
            if (sides > 8)
                mesh.Edge(to + here * toRadius, to + next * toRadius);
        }
    }

    private static void Cap(ShapeMesh mesh, Vector3 middle, Vector3 normal, float radius, int sides)
    {
        var (a, b) = Across(normal);
        for (var i = 0; i < sides; i += 2)
        {
            Vector3 On(int k)
            {
                var (sin, cos) = MathF.SinCos(k * 2f * MathF.PI / sides);
                return middle + (a * cos + b * sin) * radius;
            }

            mesh.Quad(middle, On(i), On(i + 1), On(i + 2), normal, normal, normal, normal);
        }
    }

    /// <param name="lean">Degrees around the X axis.</param>
    private static ShapeMesh Box(Vector3 middle, Vector3 size, float lean)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, lean * MathF.PI / 180f);
        Vector3 Corner(int x, int y, int z) => middle + Vector3.Transform(new Vector3(x * size.X, y * size.Y, z * size.Z) * 0.5f, turn);
        return Block(Corner(-1, -1, -1), Corner(1, -1, -1), Corner(1, -1, 1), Corner(-1, -1, 1), Corner(-1, 1, -1), Corner(1, 1, -1), Corner(1, 1, 1), Corner(-1, 1, 1));
    }

    private static ShapeMesh Sheet(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float thick)
    {
        var up = Vector3.Normalize(Vector3.Cross(b - a, c - a)) * thick * 0.5f;
        return Block(a - up, b - up, c - up, d - up, a + up, b + up, c + up, d + up);
    }

    /// <summary>Six sides from the four corners of the bottom and the four of the top.</summary>
    private static ShapeMesh Block(params Vector3[] c)
    {
        var mesh = new ShapeMesh();
        var middle = c.Aggregate(Vector3.Zero, (sum, p) => sum + p) / 8f;
        foreach (var side in new[] { (0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0) })
        {
            var (p, q, r, s) = (c[side.Item1], c[side.Item2], c[side.Item3], c[side.Item4]);
            // Every side looks away from the middle, whichever way round the corners were given.
            if (Vector3.Dot(Vector3.Cross(q - p, r - p), p - middle) >= 0f)
                mesh.Quad(p, q, r, s);
            else
                mesh.Quad(s, r, q, p);
        }

        for (var i = 0; i < 4; i++)
        {
            mesh.Edge(c[i], c[(i + 1) % 4]);
            mesh.Edge(c[4 + i], c[4 + (i + 1) % 4]);
            mesh.Edge(c[i], c[4 + i]);
        }

        return mesh;
    }
}
