using System.Numerics;

namespace ExpandedMenus.Storm;

/// <summary>The height of a stormy sea: long swell with shorter waves on top, all running with the wind.</summary>
public sealed class Waves
{
    private readonly struct Wave
    {
        public readonly float X, Z, High, Turn, Sharp;

        /// <summary>From here on the wave is too small to be seen, and would only flicker.</summary>
        public readonly float Far;

        public Wave(float length, float degrees, float high, float sharp)
        {
            var k = MathF.Tau / length;
            X = k * MathF.Sin(degrees * MathF.PI / 180);
            Z = k * MathF.Cos(degrees * MathF.PI / 180);
            High = high;
            Sharp = sharp;
            Turn = MathF.Sqrt(9.81f * k);
            Far = length * 26;
        }
    }

    private static readonly Wave[] All =
    {
        new(97, 215, 2.1f, 0.35f),
        new(61, 248, 1.35f, 0.45f),
        new(37, 190, 0.75f, 0.5f),
        new(23, 262, 0.46f, 0.55f),
        new(13.7f, 222, 0.27f, 0.6f),
        new(8.3f, 176, 0.17f, 0.6f),
        new(5.1f, 241, 0.105f, 0.6f),
        new(3.3f, 205, 0.066f, 0.6f),
    };

    private readonly float[] _phase = new float[All.Length];

    /// <summary>The highest and lowest a wave can be.</summary>
    public static readonly float Most = All.Sum(w => w.High * (1 + w.Sharp));

    /// <summary>For this moment, with the sea passing by under the helicopter.</summary>
    public void Set(double seconds, double travelled)
    {
        for (var i = 0; i < All.Length; i++)
            _phase[i] = (float)((travelled * All[i].Z - seconds * All[i].Turn) % Math.Tau);
    }

    /// <summary>The height at a place and how steep it is along x and z. "far" = how far away it is looked at from.</summary>
    public float Height(float x, float z, float far, out float slopeX, out float slopeZ)
    {
        float high = 0, sx = 0, sz = 0;
        for (var i = 0; i < All.Length; i++)
        {
            ref readonly var w = ref All[i];
            if (far >= w.Far)
                continue;
            var fade = MathF.Min(1, (w.Far - far) / (w.Far * 0.5f));
            var (sin, cos) = MathF.SinCos(w.X * x + w.Z * z + _phase[i]);
            // Narrow crests and wide valleys: a second wave of half the length on top of the first.
            high += fade * w.High * (sin - w.Sharp * 0.5f * (1 - 2 * sin * sin));
            var steep = fade * w.High * (cos + w.Sharp * 2 * sin * cos);
            sx += steep * w.X;
            sz += steep * w.Z;
        }
        slopeX = sx;
        slopeZ = sz;
        return high;
    }
}
