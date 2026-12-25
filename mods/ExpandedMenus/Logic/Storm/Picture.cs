using System.Numerics;

namespace ExpandedMenus.Storm;

/// <summary>
/// The background of the main menu: a helicopter with a search light that flies over the sea in a storm at night. Everything is
/// worked out here as coloured triangles, so it looks the same on every graphics setting and needs nothing from the game.
/// </summary>
public sealed class Picture
{
    private const float Speed = 38, Altitude = 19;
    private const int Columns = 150, Rows = 120, CloudColumns = 28, CloudRows = 12, Drops = 520;
    private const float Low = -0.62f;

    private static readonly Vector3 Moon = Vector3.Normalize(new Vector3(0.75f, 0.5f, 0.55f));
    private static readonly Vector3 MoonTint = new(0.52f, 0.64f, 0.74f);
    private static readonly Vector3 FlashTint = new(0.72f, 0.82f, 1f);
    private static readonly Vector3 Horizon = new(0.085f, 0.115f, 0.14f), Top = new(0.012f, 0.018f, 0.027f), Deep = new(0.006f, 0.016f, 0.022f);
    private static readonly HelicopterModel Model = new();

    private readonly Waves _waves = new();
    private readonly Vector3[] _placed = new Vector3[Model.Points.Count];
    private readonly Vector3[] _seen = new Vector3[Model.Points.Count];
    private readonly uint[] _shade = new uint[Model.Points.Count * 4];
    private readonly bool[] _shaded = new bool[Model.Points.Count * 4];
    private readonly bool[] _front = new bool[Model.Faces.Count];
    private readonly float[] _far = new float[Model.Faces.Count];
    private readonly int[] _order = new int[Model.Faces.Count];

    private readonly Layer _sky = new("Sky", Paint.Plain, 2 * 24, 23 * 6);
    private readonly Layer _clouds = new("Clouds", Paint.Cloud, 2 * (CloudColumns + 1) * (CloudRows + 1), 2 * CloudColumns * CloudRows * 6, true);
    private readonly Layer _bolt = new("Bolt", Paint.Plain, 5200, 11700);
    private readonly Layer _sea = new("Sea", Paint.Plain, (Columns + 1) * (Rows + 1), Columns * Rows * 6, true);
    private readonly Layer _mist = new("Mist", Paint.Cloud, 3 * 13 * 3, 3 * 12 * 2 * 6);
    private readonly Layer _beam = new("Beam", Paint.Plain, 200, 900);
    private readonly Layer _craft = new("Helicopter", Paint.Plain, 26000, 42000);
    private readonly Layer _lights = new("Lights", Paint.Glow, 80, 120);
    private readonly Layer _rain = new("Rain", Paint.Plain, Drops * 4, Drops * 6);

    /// <summary>From the back to the front.</summary>
    public readonly Layer[] Layers;

    private Camera _eye;
    private Matrix4x4 _pose;
    private float _aspect;
    private float _flash;
    private Vector3 _flashFrom;
    private Vector2 _pool;

    public Picture()
    {
        Layers = new[] { _sky, _clouds, _bolt, _sea, _mist, _beam, _craft, _lights, _rain };
        Grid(_clouds, 2, CloudColumns, CloudRows);
        Grid(_sea, 1, Columns, Rows);
    }

    /// <summary>Where the middle of the helicopter is on the screen, and how wide it is.</summary>
    public (Vector2 Middle, float Wide) Craft { get; private set; }

    private static void Grid(Layer layer, int times, int columns, int rows)
    {
        for (var t = 0; t < times; t++)
        for (var r = 0; r < rows; r++)
        for (var c = 0; c < columns; c++)
        {
            var a = t * (columns + 1) * (rows + 1) + r * (columns + 1) + c;
            layer.Quad(a, a + 1, a + columns + 2, a + columns + 1);
        }
        layer.Points = layer.At.Length;
    }

    /// <summary>Works out the picture for a moment.</summary>
    /// <param name="seconds">Since the menu opened.</param>
    /// <param name="aspect">How much wider than high the screen is.</param>
    /// <param name="lightning">Off: no flashes at all.</param>
    public void Draw(double seconds, float aspect, bool lightning)
    {
        _aspect = Math.Clamp(aspect, 0.5f, 4);
        var t = (float)(seconds % 100000);
        var strike = lightning ? Lightning.At(seconds) : default;
        _flash = strike.Light;

        // The helicopter fights the wind a little; the eye flies beside it and slowly drifts around it.
        var sway = new Vector3(0.7f * MathF.Sin(t * 0.43f) + 0.25f * MathF.Sin(t * 1.13f), 0.45f * MathF.Sin(t * 0.61f + 1) + 0.12f * MathF.Sin(t * 1.9f), 0.5f * MathF.Sin(t * 0.29f));
        var roll = 0.055f * MathF.Sin(t * 0.43f + 0.9f) + 0.02f * MathF.Sin(t * 1.31f);
        var pitch = 0.1f + 0.022f * MathF.Sin(t * 0.67f);
        var yaw = 0.05f * MathF.Sin(t * 0.31f + 2);
        _pose = Matrix4x4.CreateRotationZ(roll) * Matrix4x4.CreateRotationX(pitch) * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(sway);
        var around = -2.3f + 0.3f * MathF.Sin(t * 0.061f);
        var distance = (22.5f + 2 * MathF.Sin(t * 0.047f + 1)) * Math.Clamp(1.75f / _aspect, 1, 1.7f);
        var from = new Vector3(MathF.Sin(around) * distance, 0.2f + 1.5f * MathF.Sin(t * 0.053f), MathF.Cos(around) * distance);
        // On narrow screens closer to the middle, so that it stays in the picture.
        var spot = new Vector2(MathF.Min(0.27f, _aspect * 0.5f - 0.45f), 0.075f);
        _eye = Camera.LookingAt(from, new Vector3(0, 1, 0), spot, 0.02f * MathF.Sin(t * 0.37f) + 0.006f * MathF.Sin(t * 2.3f), 1.15f);

        var side = Vector3.Normalize(new Vector3(_eye.Ahead.X, 0, _eye.Ahead.Z)) * 2 + new Vector3(_eye.Right.X, 0, _eye.Right.Z) * strike.Side;
        _flashFrom = Vector3.Normalize(side + new Vector3(0, 0.8f, 0));

        Sky();
        Clouds(t, strike.Side);
        Bolt(strike);
        _waves.Set(seconds, seconds * Speed);
        Beam(t);
        Sea(seconds);
        Mist(t);
        Craft_(t);
        Rain(seconds);
    }

    private float HorizonAt(float x) => -(_eye.Ahead.Y * _eye.Zoom + _eye.Right.Y * x) / _eye.Up.Y;

    // ------------------------------------------------------------ sky

    private Vector3 SkyTint(float above)
    {
        var k = 1 - MathF.Exp(-MathF.Max(0, above) * 4.2f);
        return Vector3.Lerp(Horizon, Top, k) + FlashTint * (_flash * (0.05f + 0.14f * (1 - k)));
    }

    private void Sky()
    {
        _sky.Start();
        var half = _aspect / 2 + 0.02f;
        for (var r = 0; r < 24; r++)
        {
            var y = HorizonAt(0) - 0.1f + r / 23f * MathF.Max(0.3f, 0.65f - HorizonAt(0));
            var tint = Tints.Of(SkyTint(y - HorizonAt(0)));
            _sky.Point(new Vector2(-half, y), tint);
            _sky.Point(new Vector2(half, y), tint);
            if (r > 0)
                _sky.Quad(r * 2 - 2, r * 2 - 1, r * 2 + 1, r * 2);
        }
        _sky.End();
    }

    private void Clouds(float t, float side)
    {
        var half = _aspect / 2 + 0.02f;
        for (var sheet = 0; sheet < 2; sheet++)
        for (var r = 0; r <= CloudRows; r++)
        for (var c = 0; c <= CloudColumns; c++)
        {
            var i = sheet * (CloudColumns + 1) * (CloudRows + 1) + r * (CloudColumns + 1) + c;
            var x = -half + 2 * half * c / CloudColumns;
            var k = r / (float)CloudRows;
            var above = 0.004f + k * k * 0.75f;
            var y = HorizonAt(x) + above;
            // The clouds hang as a flat ceiling: far away they are close together.
            var way = _eye.Through(x, y);
            var high = sheet == 0 ? 1.0f : 0.62f;
            var by = high / MathF.Max(way.Y, 0.03f);
            var u = way.X * by * 0.21f + t * 0.0031f * (1 + sheet);
            var v = way.Z * by * 0.13f + t * (0.0042f + 0.003f * sheet);
            _clouds.At[i] = new Vector3(x, y, 0);
            _clouds.Uv[i] = new Vector2(u + sheet * 0.37f, v);
            var near = MathF.Exp(-MathF.Pow((x - side * _aspect / 2) * 1.6f, 2) - above * above * 6);
            var lit = sheet == 0 ? new Vector3(0.1f, 0.135f, 0.16f) : new Vector3(0.018f, 0.026f, 0.034f);
            lit = Vector3.Lerp(lit, Horizon, MathF.Exp(-above * 9));
            lit += FlashTint * (_flash * (sheet == 0 ? 0.12f + 0.62f * near : 0.03f + 0.2f * near));
            var alpha = (sheet == 0 ? 0.75f : 0.85f) * Math.Clamp(above * 9, 0, 1);
            _clouds.Tint[i] = Tints.Of(lit, alpha);
        }
    }

    private void Bolt(Lightning.Strike strike)
    {
        _bolt.Start();
        if (strike.Bolt > 0.01f)
        {
            var x = strike.Side * _aspect / 2;
            var foot = HorizonAt(x) - 0.002f;
            Fork(new Vector2(x, foot + 0.36f), new Vector2(x + (Noise.Of(strike.Seed, 20) - 0.5f) * 0.2f, foot), strike.Seed, 0, strike.Bolt);
        }
        _bolt.End();
    }

    private void Fork(Vector2 from, Vector2 to, int seed, int depth, float bright)
    {
        const int parts = 20;
        var last = from;
        var length = (to - from).Length();
        var wide = depth == 0 ? 0.0011f : 0.0006f;
        for (var i = 1; i <= parts; i++)
        {
            var k = i / (float)parts;
            var next = Vector2.Lerp(from, to, k);
            if (i < parts)
                next += new Vector2(Noise.Of(seed * 31 + i, 40 + depth) - 0.5f, (Noise.Of(seed * 31 + i, 60 + depth) - 0.5f) * 0.3f) * length * 0.13f;
            var strong = bright * (depth == 0 ? 1 : 0.7f * (1 - k));
            var thin = Tints.Of(new Vector3(0.93f, 0.96f, 1), strong);
            _bolt.Line(last, next, 0.004f, 0.004f, Tints.Of(FlashTint, strong * 0.12f), Tints.Of(FlashTint, strong * 0.12f), 0.02f);
            _bolt.Line(last, next, wide, wide, thin, thin, 0.0012f);
            if (depth == 0 && i is > 2 and < parts - 2 && Noise.Of(seed * 17 + i, 80 + depth) < 0.24f)
            {
                var way = new Vector2((Noise.Of(seed * 13 + i, 90) - 0.5f) * 1.7f, -0.8f) * length * (0.18f + 0.2f * Noise.Of(seed + i, 91));
                Fork(next, next + way, seed * 7 + i, depth + 1, strong * 0.7f);
            }
            last = next;
        }
    }

    // ------------------------------------------------------------ sea

    private void Sea(double seconds)
    {
        var half = _aspect / 2 + 0.03f;
        var travelled = (float)(seconds * Speed % Noise.Repeats);
        for (var r = 0; r <= Rows; r++)
        {
            // The first row is the horizon, the last one below the screen. Most rows are far away, where the waves are small.
            var k = r / (float)Rows;
            for (var c = 0; c <= Columns; c++)
            {
                var x = -half + 2 * half * c / Columns;
                var horizon = HorizonAt(x);
                var below = 0.0016f + MathF.Pow(k, 1.7f) * (horizon - Low);
                var way = _eye.Through(x, horizon - below);
                var by = (Altitude + _eye.At.Y) / MathF.Max(-way.Y, 1e-4f);
                var far = by * way.Length();
                float px = _eye.At.X + way.X * by, pz = _eye.At.Z + way.Z * by;
                var high = _waves.Height(px, pz, far, out var sx, out var sz);
                var at = new Vector3(px, high - Altitude, pz);
                var seen = _eye.See(at);
                var i = r * (Columns + 1) + c;
                _sea.At[i] = new Vector3(x, r == 0 ? horizon + 0.001f : seen.Y, 0);
                _sea.Tint[i] = Tints.Of(SeaTint(at, sx, sz, high, far, -way / way.Length(), travelled));
            }
        }
    }

    private Vector3 SeaTint(Vector3 at, float sx, float sz, float high, float far, Vector3 toEye, float travelled)
    {
        // Small ripples that no wave of the grid shows: they break the light up.
        var near = Math.Clamp(1 - far / 260, 0, 1);
        var ripple = Noise.Rough(at.X * 0.9f, (at.Z + travelled) * 0.9f) - 0.5f;
        var normal = Vector3.Normalize(new Vector3(-sx * 1.15f - ripple * 0.5f * near, 1, -sz * 1.15f + ripple * 0.35f * near));
        var facing = MathF.Max(0, Vector3.Dot(normal, toEye));
        var mirror = 0.03f + 0.97f * MathF.Pow(1 - facing, 5);
        var back = Vector3.Reflect(-toEye, normal);
        var tint = Vector3.Lerp(Deep * (1 + 0.35f * high), SkyTint(MathF.Max(0.02f, back.Y)) * 0.95f, Math.Clamp(mirror, 0, 1));

        // The brighter part of the sky, behind the clouds, on the water.
        var gleam = MathF.Pow(MathF.Max(0, Vector3.Dot(back, Moon)), 26);
        tint += MoonTint * (gleam * 0.34f);
        if (_flash > 0)
            tint += FlashTint * (_flash * (0.03f + 0.55f * MathF.Pow(MathF.Max(0, Vector3.Dot(back, _flashFrom)), 9)));

        // White water where the wind tears the crests, and streaks of old foam.
        var torn = Noise.Rough(at.X * 0.22f, (at.Z + travelled) * 0.22f + 31);
        var crest = Math.Clamp((high - 1.7f) * 0.55f, 0, 1) * Math.Clamp((torn - 0.4f) * 5, 0, 1);
        var streak = Math.Clamp((Noise.Rough(at.X * 0.35f + 17, (at.Z + travelled) * 0.09f) - 0.6f) * 3.2f, 0, 1) * 0.28f;
        var foam = Math.Clamp(crest * 0.8f + streak, 0, 1) * Math.Clamp(1.15f - far / 420, 0, 1);
        tint = Vector3.Lerp(tint, new Vector3(0.2f, 0.245f, 0.27f) + FlashTint * (_flash * 0.35f), foam);

        // The search light on the water.
        float dx = at.X - _pool.X, dz = at.Z - _pool.Y;
        var lit = MathF.Exp(-(dx * dx / 30 + dz * dz / 62));
        if (lit > 0.004f)
            tint += new Vector3(0.72f, 0.76f, 0.72f) * (lit * (0.2f + 0.45f * foam + 0.9f * MathF.Pow(MathF.Max(0, normal.Z * -0.4f + normal.Y * 0.92f), 24) * (0.4f + ripple + 0.3f)));

        // Far away everything is lost in the rain.
        var haze = 1 - MathF.Exp(-far / 620);
        return Vector3.Lerp(tint, SkyTint(0.01f), haze);
    }

    private void Mist(float t)
    {
        _mist.Start();
        var half = _aspect / 2 + 0.02f;
        for (var sheet = 0; sheet < 3; sheet++)
        {
            var middle = -0.004f - 0.02f * sheet * sheet;
            var high = 0.018f + 0.022f * sheet;
            var first = _mist.Points;
            for (var c = 0; c <= 12; c++)
            {
                var x = -half + 2 * half * c / 12;
                var u = x * (1.3f - 0.3f * sheet) + t * (0.004f + 0.012f * sheet) + sheet * 0.3f;
                var tint = SkyTint(0) * 1.15f;
                for (var r = 0; r < 3; r++)
                    _mist.Point(new Vector2(x, HorizonAt(x) + middle + (r - 1) * high), Tints.Of(tint, r == 1 ? 0.6f - 0.14f * sheet : 0), new Vector2(u, 0.1f * r + sheet * 0.4f + t * 0.002f));
                if (c == 0)
                    continue;
                for (var r = 0; r < 2; r++)
                {
                    var a = first + (c - 1) * 3 + r;
                    _mist.Quad(a, a + 1, a + 4, a + 3);
                }
            }
        }
        _mist.End();
    }

    // ------------------------------------------------------------ helicopter

    private void Beam(float t)
    {
        _beam.Start();
        var lamp = Vector3.Transform(HelicopterModel.Lamp, _pose);
        // It looks for something: the light wanders over the water ahead.
        _pool = new Vector2(lamp.X + 4.5f * MathF.Sin(t * 0.33f) + 2 * MathF.Sin(t * 0.71f), lamp.Z + 13 + 3 * MathF.Sin(t * 0.21f + 1));
        var foot = new Vector3(_pool.X, -Altitude + 0.6f, _pool.Y);
        var from = _eye.See(lamp);
        var middle = _eye.See(foot);
        // The two edges of the cone, as seen from here.
        var way = new Vector2(middle.X - from.X, middle.Y - from.Y);
        var across = Vector2.Normalize(new Vector2(-way.Y, way.X));
        var wide = 5.2f * _eye.Zoom / middle.Z;
        const int parts = 12;
        for (var i = 0; i <= parts; i++)
        {
            var k = i / (float)parts;
            var at = new Vector2(from.X, from.Y) + way * k;
            var w = 0.004f + (wide - 0.004f) * k;
            var strong = 0.3f * MathF.Pow(1 - k, 1.5f) + 0.055f * (1 - k * 0.8f);
            for (var s = -3; s <= 3; s++)
            {
                var e = 1 - MathF.Abs(s) / 3f;
                _beam.Point(at + across * (w * s / 3), Tints.Of(new Vector3(0.83f, 0.88f, 0.86f), strong * e * e * (3 - 2 * e)));
            }
            if (i == 0)
                continue;
            for (var s = 0; s < 6; s++)
            {
                var a = (i - 1) * 7 + s;
                _beam.Quad(a, a + 1, a + 8, a + 7);
            }
        }
        _beam.End();
    }

    private void Craft_(float t)
    {
        var points = Model.Points;
        for (var i = 0; i < points.Count; i++)
        {
            _placed[i] = Vector3.Transform(points[i], _pose);
            _seen[i] = _eye.See(_placed[i]);
        }
        Array.Clear(_shaded);
        var count = 0;
        for (var i = 0; i < Model.Faces.Count; i++)
        {
            var f = Model.Faces[i];
            Vector3 a = _seen[f.A], b = _seen[f.B], c = _seen[f.C];
            _front[i] = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X) < 0;
            if (!_front[i])
                continue;
            _far[count] = -(a.Z + b.Z + c.Z);
            _order[count++] = i;
        }
        Array.Sort(_far, _order, 0, count);
        _craft.Start();
        const float soft = 0.0011f;
        for (var n = 0; n < count; n++)
        {
            var i = _order[n];
            var f = Model.Faces[i];
            Vector2 a = Flat(f.A), b = Flat(f.B), c = Flat(f.C);
            uint ta = Shade(f.A, f.Stuff), tb = Shade(f.B, f.Stuff), tc = Shade(f.C, f.Stuff);
            _craft.Triangle(_craft.Point(a, ta), _craft.Point(b, tb), _craft.Point(c, tc));
            // A soft edge where the shape ends: the menu draws without smoothing.
            for (var side = 0; side < 3; side++)
            {
                var next = Model.Beside[i * 3 + side];
                if (next >= 0 && _front[next])
                    continue;
                var (from, to, tf, tt) = side == 0 ? (a, b, ta, tb) : side == 1 ? (b, c, tb, tc) : (c, a, tc, ta);
                var along = to - from;
                var length = along.Length();
                if (length < 1e-6f)
                    continue;
                var outward = new Vector2(-along.Y, along.X) / length * soft;
                int p = _craft.Point(from, tf), q = _craft.Point(to, tt);
                _craft.Quad(p, _craft.Point(from + outward, tf & 0xFFFFFF), _craft.Point(to + outward, tt & 0xFFFFFF), q);
            }
        }
        Rotor(t);
        _craft.End();
        Lights(t);

        float left = float.MaxValue, right = float.MinValue, low = float.MaxValue, high = float.MinValue;
        foreach (var p in _seen)
        {
            left = MathF.Min(left, p.X);
            right = MathF.Max(right, p.X);
            low = MathF.Min(low, p.Y);
            high = MathF.Max(high, p.Y);
        }
        Craft = (new Vector2((left + right) / 2, (low + high) / 2), right - left);
    }

    private Vector2 Flat(int i) => new(_seen[i].X, _seen[i].Y);

    private uint Shade(int i, Stuff stuff)
    {
        var slot = i * 4 + (int)stuff;
        if (_shaded[slot])
            return _shade[slot];
        _shaded[slot] = true;
        var normal = Vector3.TransformNormal(Model.Normals[i], _pose);
        var toEye = Vector3.Normalize(_eye.At - _placed[i]);
        var paint = stuff switch
        {
            Stuff.Body => new Vector3(0.22f, 0.245f, 0.265f),
            Stuff.Stripe => new Vector3(0.78f, 0.12f, 0.07f),
            Stuff.Glass => new Vector3(0.03f, 0.04f, 0.05f),
            _ => new Vector3(0.11f, 0.12f, 0.13f),
        };
        var up = normal.Y * 0.5f + 0.5f;
        var light = Vector3.Lerp(new Vector3(0.3f, 0.35f, 0.36f), new Vector3(0.62f, 0.74f, 0.84f), up);
        light += MoonTint * (1.3f * MathF.Max(0, Vector3.Dot(normal, Moon)));
        light += FlashTint * (_flash * (0.3f + 1.5f * MathF.Max(0, Vector3.Dot(normal, _flashFrom))));
        var tint = paint * light;
        // Wet: it shines, most at its edges.
        var edge = MathF.Pow(1 - MathF.Max(0, Vector3.Dot(normal, toEye)), 4);
        var shiny = stuff == Stuff.Glass ? 1 : stuff == Stuff.Dark ? 0.25f : 0.5f;
        var back = Vector3.Reflect(-toEye, normal);
        tint += SkyTint(MathF.Max(0, back.Y)) * (shiny * (0.12f + 1.7f * edge));
        tint += MoonTint * (shiny * 0.75f * MathF.Pow(MathF.Max(0, Vector3.Dot(back, Moon)), stuff == Stuff.Glass ? 60 : 18));
        tint += FlashTint * (shiny * _flash * 0.8f * MathF.Pow(MathF.Max(0, Vector3.Dot(back, _flashFrom)), 20));
        if (stuff == Stuff.Glass)
            tint += new Vector3(0.3f, 0.19f, 0.08f) * (0.35f + 0.65f * MathF.Max(0, Vector3.Dot(normal, toEye)));
        return _shade[slot] = Tints.Of(tint);
    }

    /// <summary>The blades turn too fast to be seen: a faint disc, and a trail behind each of the four.</summary>
    private void Rotor(float t)
    {
        const int around = 72;
        var turn = t * 17.3f % MathF.Tau;
        var tint = new Vector3(0.24f, 0.285f, 0.32f) + FlashTint * (_flash * 0.35f);
        Vector2 On(float angle, float radius)
        {
            var (sin, cos) = MathF.SinCos(angle);
            var s = _eye.See(Vector3.Transform(new Vector3(cos * radius, HelicopterModel.RotorHigh + 0.012f * radius * radius, sin * radius), _pose));
            return new Vector2(s.X, s.Y);
        }

        float Strong(float angle)
        {
            var behind = ((turn - angle) % (MathF.Tau / 4) + MathF.Tau / 4) % (MathF.Tau / 4) / (MathF.Tau / 4);
            return 0.16f + 0.62f * MathF.Exp(-behind * 6);
        }

        var first = _craft.Points;
        for (var s = 0; s <= around; s++)
        {
            var angle = turn + s * MathF.Tau / around;
            var strong = Strong(s == 0 ? turn : angle - 1e-3f);
            _craft.Point(On(angle, 0.3f), Tints.Of(tint, strong * 0.9f));
            _craft.Point(On(angle, HelicopterModel.RotorRadius * 0.93f), Tints.Of(tint, strong * 0.75f));
            _craft.Point(On(angle, HelicopterModel.RotorRadius), Tints.Of(tint, 0));
            if (s == 0)
                continue;
            for (var r = 0; r < 2; r++)
            {
                var a = first + (s - 1) * 3 + r;
                _craft.Quad(a, a + 1, a + 4, a + 3);
            }
        }
    }

    private void Lights(float t)
    {
        _lights.Start();
        void Light(Vector3 at, Vector3 tint, float size, float strong)
        {
            if (strong <= 0)
                return;
            var seen = _eye.See(Vector3.Transform(at, _pose));
            var by = _eye.Zoom / seen.Z;
            _lights.Spot(new Vector2(seen.X, seen.Y), size * by, size * by, Tints.Of(tint, strong * 0.3f));
            _lights.Spot(new Vector2(seen.X, seen.Y), size * 0.45f * by, size * 0.45f * by, Tints.Of(tint, strong * 0.35f));
            _lights.Spot(new Vector2(seen.X, seen.Y), size * 0.16f * by, size * 0.16f * by, Tints.Of(Vector3.Lerp(tint, Vector3.One, 0.6f), strong));
        }

        var beat = t % 1.4f;
        Light(HelicopterModel.LeftLight, new Vector3(1, 0.12f, 0.08f), 0.6f, 0.7f);
        Light(HelicopterModel.RightLight, new Vector3(0.1f, 1, 0.35f), 0.6f, 0.7f);
        Light(HelicopterModel.TailLight, new Vector3(0.9f, 0.95f, 1), 0.9f, beat < 0.12f ? 1 - beat / 0.12f : 0);
        Light(HelicopterModel.Beacon, new Vector3(1, 0.1f, 0.06f), 1f, MathF.Pow(MathF.Max(0, MathF.Sin(t * 4.2f)), 6));
        Light(HelicopterModel.Lamp, new Vector3(0.92f, 0.96f, 1), 1.5f, 0.9f);
        // The light it throws on the water.
        var pool = _eye.See(new Vector3(_pool.X, -Altitude + 0.5f, _pool.Y));
        var wide = _eye.Zoom / pool.Z;
        _lights.Spot(new Vector2(pool.X, pool.Y), 14 * wide, 6 * wide, Tints.Of(new Vector3(0.7f, 0.78f, 0.78f), 0.16f));
        _lights.End();
    }

    // ------------------------------------------------------------ rain

    private void Rain(double seconds)
    {
        _rain.Start();
        var half = _aspect / 2 + 0.2f;
        for (var i = 0; i < Drops; i++)
        {
            // Three depths: near ones are long, fast and few.
            var near = Noise.Of(i, 30);
            near = near * near * near;
            var speed = 1.5f + 2.6f * near;
            var life = 1.5f / speed;
            var turn = seconds / life + Noise.Of(i, 31);
            var round = (int)(Math.Floor(turn) % 1000003);
            var k = (float)(turn - Math.Floor(turn));
            var gust = 0.3f + 0.05f * MathF.Sin((float)(seconds % 1000) * 0.5f) + (Noise.Of(i, 32) - 0.5f) * 0.05f;
            var x = -half + 2 * half * Noise.Of(i + round * 7919, 33);
            var at = new Vector2(x + gust * (0.75f - 1.5f * k), 0.75f - 1.5f * k);
            var way = Vector2.Normalize(new Vector2(-gust, -1)) * (0.03f + 0.085f * near);
            var side = new Vector2(-way.Y, way.X);
            side = Vector2.Normalize(side) * (0.00055f + 0.0009f * near);
            var tint = new Vector3(0.6f, 0.68f, 0.74f) + FlashTint * (_flash * 0.3f);
            var strong = 0.07f + 0.1f * near + 0.12f * _flash;
            var a = _rain.Point(at, Tints.Of(tint, 0));
            var b = _rain.Point(at + way * 0.7f - side, Tints.Of(tint, strong));
            var c = _rain.Point(at + way, Tints.Of(tint, 0));
            var d = _rain.Point(at + way * 0.7f + side, Tints.Of(tint, strong));
            _rain.Quad(a, b, c, d);
        }
        _rain.End();
    }
}
