using System.Globalization;

namespace ExpandedCore;

/// <summary>The numbers of the AK-74. What a hit does is in <see cref="GunRules"/> (<see cref="Gun.Assault"/>).</summary>
public static class AkRules
{
    public const int Magazine = 30;
    public const float RoundsPerMinute = 650f;

    /// <summary>What the game does with a hit where our rules leave it to the game: a bit more than its rifle.</summary>
    public const float MoreDamage = 1.15f;

    /// <summary>Rounds that lie with the rifle, and how many fit into the bag at least.</summary>
    public const int FoundRounds = 90, RoundsInBag = 180;

    public const string Tactical = "reload", TacticalOther = "reload2", Empty = "reloadEmpty", Shot = "shot", Hold = "hold";

    /// <summary>When the magazine comes out, when the new one sits, and when the bolt is pulled (0: not at all). Read from the animations.</summary>
    public static (float Out, float In, float Bolt) Times(string clip) => clip switch
    {
        Tactical => (1.15f, 1.92f, 0f),
        TacticalOther => (0.97f, 1.66f, 0f),
        Empty => (1.15f, 1.92f, 2.42f),
        _ => (0f, 0f, 0f),
    };

    public static string ReloadFor(int left, bool other) => left <= 0 ? Empty : other ? TacticalOther : Tactical;

    public static bool IsReload(string clip) => clip is Tactical or TacticalOther or Empty;

    /// <summary>Half the angle of the cone, in degrees. Aimed it is a rifle, from the hip and in long bursts it is not a laser.</summary>
    public static float Spread(bool aims, bool moves, float heat)
    {
        heat = Math.Clamp(heat, 0f, 1f);
        var spread = aims ? 0.1f + 0.45f * heat : 1.1f + 1.7f * heat;
        return moves ? spread * 1.4f + 0.05f : spread;
    }

    /// <summary>How far one shot turns the view, in degrees: up, and to the side.</summary>
    /// <param name="chance">Between -1 and 1.</param>
    public static (float Up, float Side) Kick(bool aims, float heat, float chance)
    {
        var up = (aims ? 0.38f : 0.5f) * (1f - 0.35f * Math.Clamp(heat, 0f, 1f)); // A long burst settles.
        return (up, chance * (aims ? 0.16f : 0.28f) + 0.03f);
    }
}

/// <summary>Automatic fire: the time between two shots stays right at any frame rate, and the rifle gets less exact in a long burst.</summary>
public sealed class AkTrigger
{
    private const float ColdAfter = 0.55f;
    private const float PerShot = 0.11f;
    private float _next;
    private float _last = -100f;
    private float _heat;
    private bool _mustLetGo = true;

    public static float Pause => 60f / AkRules.RoundsPerMinute;

    /// <summary>0 cold, 1 after a long burst.</summary>
    public float Heat(float now) => Math.Max(0f, _heat - Math.Max(0f, now - _last - Pause) / ColdAfter);

    /// <summary>Whoever holds the button while taking the rifle out, or while the magazine runs empty, has to press again.</summary>
    public void LetGoFirst() => _mustLetGo = true;

    /// <summary>Asked in every frame.</summary>
    /// <returns>True when a shot is due now.</returns>
    public bool Update(float now, bool pressed, bool ready)
    {
        if (!pressed)
            _mustLetGo = false;
        if (!pressed || _mustLetGo || !ready || now < _next)
            return false;
        _heat = Math.Min(1f, Heat(now) + PerShot);
        // What the frame came too late is made up for by the next shot, but a pause is not.
        _next = Math.Max(_next, now - Pause * 0.6f) + Pause;
        _last = now;
        return true;
    }
}

/// <summary>The view goes up with every shot, quickly but not in one jump, and comes back a part of the way.</summary>
public sealed class AkRecoil
{
    private const float Quick = 28f, Slow = 7f, ComesBack = 0.4f;
    private float _up, _side, _back;

    public void Kick(float up, float side)
    {
        _up += up;
        _side += side;
        _back += up * ComesBack;
    }

    public bool IsBusy => Math.Abs(_up) + Math.Abs(_side) + Math.Abs(_back) > 0.002f;

    /// <summary>How far to turn the view in this frame.</summary>
    public (float Up, float Side) Step(float seconds)
    {
        var now = 1f - MathF.Exp(-Quick * seconds);
        var (up, side) = (_up * now, _side * now);
        _up -= up;
        _side -= side;
        if (_up < 0.05f)
        {
            var back = _back * (1f - MathF.Exp(-Slow * seconds));
            _back -= back;
            up -= back;
        }

        return (up, side);
    }

    public void Clear() => (_up, _side, _back) = (0f, 0f, 0f);
}

/// <summary>Who does what with the rifle, for the other players: "player:reload:number", the number goes up each time.</summary>
public static class AkList
{
    public static bool IsState(string text)
    {
        var words = (text ?? "").Split(':');
        return words.Length == 2 && AkRules.IsReload(words[0]) && words[1].Length is > 0 and < 10 && words[1].All(c => c is >= '0' and <= '9');
    }

    public static string Pack(IEnumerable<(ulong Player, string State)> all) =>
        string.Join(";", all.Where(a => IsState(a.State)).OrderBy(a => a.Player).Select(a => $"{a.Player.ToString(CultureInfo.InvariantCulture)}:{a.State}"));

    public static Dictionary<ulong, string> Unpack(string text)
    {
        var all = new Dictionary<ulong, string>();
        foreach (var part in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var cut = part.IndexOf(':');
            if (cut > 0 && ulong.TryParse(part[..cut], NumberStyles.None, CultureInfo.InvariantCulture, out var player) && IsState(part[(cut + 1)..]))
                all[player] = part[(cut + 1)..];
        }

        return all;
    }
}

/// <summary>What the world remembers: where the rifles lie, and which players took theirs. Everybody finds one.</summary>
public sealed class AkFinds
{
    private const int MostPlayers = 64;
    private readonly HashSet<string> _took = new();

    public (float X, float Y, float Z)? Spot { get; private set; }
    public int Count => _took.Count;

    public bool Took(string player) => _took.Contains(player);

    public bool Take(string player) => IsKey(player) && _took.Count < MostPlayers && _took.Add(player);

    /// <summary>The first one who sees the place says where it is.</summary>
    public bool Find(float x, float y, float z)
    {
        if (Spot != null || !IsInBunker(x, y, z))
            return false;
        Spot = (x, y, z);
        return true;
    }

    public void Clear()
    {
        _took.Clear();
        Spot = null;
    }

    /// <summary>The Residential bunker and its two ways in, with room around them.</summary>
    public static bool IsInBunker(float x, float y, float z) => x is > 850f and < 1500f && z is > -950f and < -250f && y is > -300f and < 600f;

    public string Write() => $"{WriteSpot()}|{string.Join(",", _took.OrderBy(t => t, StringComparer.Ordinal))}";

    public string WriteSpot() => Spot is { } s ? FormattableString.Invariant($"{s.X:0.00} {s.Y:0.00} {s.Z:0.00}") : "";

    public void Read(string text)
    {
        Clear();
        var parts = (text ?? "").Split('|');
        if (ReadSpot(parts[0]) is { } spot)
            Spot = spot;
        if (parts.Length < 2)
            return;
        foreach (var key in parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries))
            Take(key);
    }

    public static (float X, float Y, float Z)? ReadSpot(string text)
    {
        var words = (text ?? "").Split(' ');
        if (words.Length == 3 && Number(words[0], out var x) && Number(words[1], out var y) && Number(words[2], out var z) && IsInBunker(x, y, z))
            return (x, y, z);
        return null;
    }

    private static bool Number(string text, out float number) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && float.IsFinite(number);

    private static bool IsKey(string text) => !string.IsNullOrEmpty(text) && text.Length <= 20 && text.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'Z' or >= 'a' and <= 'z');
}
