namespace ExpandedCore;

/// <summary>
/// The full sack on a trader's back: round and heavy at the bottom, tied with a rope at the top. In metres, y runs up along the back,
/// z points away from it. Drawn by calculation, nothing is taken from the game.
/// </summary>
public static class BagShape
{
    private const int Around = 14;
    // Height, half width, and whether the rope begins here.
    private static readonly (float Y, float Out, bool Rope)[] Rings =
    {
        (-0.3f, 0.02f, false), (-0.28f, 0.12f, false), (-0.18f, 0.2f, false), (-0.04f, 0.215f, false), (0.1f, 0.17f, false),
        (0.2f, 0.075f, true), (0.235f, 0.075f, false), (0.3f, 0.12f, false), (0.33f, 0.1f, false), (0.27f, 0.02f, false),
    };

    public static ClothShape.Shape Make()
    {
        var points = new List<float>();
        var (cloth, rope) = (new List<int>(), new List<int>());
        for (var r = 0; r < Rings.Length - 1; r++)
        {
            // Every band has points of its own, so that the edge of the rope stays sharp.
            var first = points.Count / 3;
            foreach (var (y, far, _) in new[] { Rings[r], Rings[r + 1] })
            {
                for (var i = 0; i < Around; i++)
                {
                    var angle = MathF.Tau * i / Around;
                    // Things inside press against the cloth.
                    var bulge = far > 0.1f ? far * (1f + 0.07f * MathF.Sin(angle * 3f + y * 9f)) : far;
                    var width = Rings[r].Rope ? bulge * 1.25f : bulge;
                    points.AddRange(new[] { MathF.Cos(angle) * width, y, MathF.Sin(angle) * width * 0.8f });
                }
            }

            for (var i = 0; i < Around; i++)
            {
                var next = (i + 1) % Around;
                (Rings[r].Rope ? rope : cloth).AddRange(new[] { first + i, first + Around + i, first + Around + next, first + i, first + Around + next, first + next });
            }
        }

        return new ClothShape.Shape(points.ToArray(), cloth.ToArray(), rope.ToArray());
    }
}
