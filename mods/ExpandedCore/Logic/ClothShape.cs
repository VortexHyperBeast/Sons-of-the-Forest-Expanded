namespace ExpandedCore;

/// <summary>
/// The dark cloth of an ally: a band around the upper arm with a bright stripe in the colour of the tribe, a knot and two loose ends.
/// In units of the arm's radius, y runs along the arm. Drawn by calculation, nothing is taken from the game.
/// </summary>
public static class ClothShape
{
    private const int Around = 16;
    // Height, how far out, and whether the stripe begins here.
    private static readonly (float Y, float Out, bool Stripe)[] Rings =
    {
        (-0.75f, 0.98f, false), (-0.72f, 1.1f, false), (-0.22f, 1.14f, true), (0.2f, 1.14f, false), (0.7f, 1.12f, false), (0.74f, 0.98f, false),
    };

    /// <param name="Points">x, y, z of each point.</param>
    /// <param name="Dark">Triangles of the cloth.</param>
    /// <param name="Bright">Triangles of the stripe.</param>
    public sealed record Shape(float[] Points, int[] Dark, int[] Bright);

    public static Shape Make()
    {
        var points = new List<float>();
        var (dark, bright) = (new List<int>(), new List<int>());
        int Point(float x, float y, float z)
        {
            points.AddRange(new[] { x, y, z });
            return points.Count / 3 - 1;
        }

        void Quad(List<int> to, int a, int b, int c, int d) => to.AddRange(new[] { a, b, c, a, c, d });

        // Every stripe has points of its own, so that its edge stays sharp.
        for (var r = 0; r < Rings.Length - 1; r++)
        {
            var first = points.Count / 3;
            foreach (var (y, far, _) in new[] { Rings[r], Rings[r + 1] })
            {
                for (var i = 0; i < Around; i++)
                {
                    var angle = MathF.Tau * i / Around;
                    // Folds: cloth is never quite round.
                    var fold = far > 1f ? far + 0.035f * MathF.Sin(angle * 5f + r) : far;
                    Point(MathF.Cos(angle) * fold, y + 0.05f * MathF.Sin(angle * 2f), MathF.Sin(angle) * fold);
                }
            }

            for (var i = 0; i < Around; i++)
            {
                var next = (i + 1) % Around;
                Quad(Rings[r].Stripe ? bright : dark, first + i, first + Around + i, first + Around + next, first + next);
            }
        }

        // The knot, a small block on the outside.
        var knot = new[] { (-0.2f, -0.17f), (0.2f, -0.17f), (0.2f, 0.17f), (-0.2f, 0.17f) };
        var inner = knot.Select(k => Point(1.05f, k.Item2, k.Item1)).ToArray();
        var outer = knot.Select(k => Point(1.42f, k.Item2 * 0.7f, k.Item1 * 0.7f)).ToArray();
        for (var i = 0; i < 4; i++)
            Quad(dark, inner[i], outer[i], outer[(i + 1) % 4], inner[(i + 1) % 4]);
        Quad(dark, outer[3], outer[2], outer[1], outer[0]);

        End(-0.32f, 1.75f, dark);
        End(0.28f, 1.35f, bright);
        return new Shape(points.ToArray(), dark.ToArray(), bright.ToArray());

        // Hangs down from the knot, seen from both sides.
        void End(float side, float length, List<int> to)
        {
            const int parts = 4;
            for (var face = 0; face < 2; face++)
            {
                var first = points.Count / 3;
                for (var i = 0; i <= parts; i++)
                {
                    var along = (float)i / parts;
                    var (x, y, z) = (1.3f + 0.12f * MathF.Sin(along * 4f), -length * along, side * along);
                    Point(x, y, z - 0.13f - 0.05f * along);
                    Point(x, y, z + 0.13f + 0.05f * along);
                }

                for (var i = 0; i < parts; i++)
                {
                    var at = first + i * 2;
                    if (face == 0)
                        Quad(to, at, at + 1, at + 3, at + 2);
                    else
                        Quad(to, at, at + 2, at + 3, at + 1);
                }
            }
        }
    }
}
