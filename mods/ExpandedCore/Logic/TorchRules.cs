using System.Globalization;

namespace ExpandedCore;

public enum FlameStep
{
    None,
    Strike,
    Light,
    Out,
}

/// <summary>
/// When the torch in the left hand burns. It never burns down. It is lit again by itself after it was stored away or under water;
/// after a short break in which the game only needed the hand (reloading, the inventory) it simply goes on burning.
/// </summary>
public sealed class TorchFlame
{
    public const float StrikeTime = 1.3f;
    public const float ShortBreak = 20f;

    private bool _cold = true;
    private bool _wasHeld;
    private float _lastHeld;
    private float _lightAt = -1f;

    public bool Lit { get; private set; }

    /// <summary>The player stored it away: it has to be lit again, however soon it is back.</summary>
    public void PutAway() => _cold = true;

    public FlameStep Update(float now, bool held, bool wet)
    {
        if (wet)
            _cold = true;
        if (!held)
        {
            Lit = _wasHeld = false;
            _lightAt = -1f;
            return FlameStep.None;
        }

        if (!_wasHeld && now - _lastHeld > ShortBreak)
            _cold = true;
        _wasHeld = true;
        _lastHeld = now;
        if (wet)
        {
            _lightAt = -1f;
            var burned = Lit;
            Lit = false;
            return burned ? FlameStep.Out : FlameStep.None;
        }

        if (Lit)
            return FlameStep.None;
        if (_lightAt < 0f && _cold)
        {
            _lightAt = now + StrikeTime;
            return FlameStep.Strike;
        }

        if (_lightAt >= 0f && now < _lightAt)
            return FlameStep.None;
        Lit = true;
        _cold = false;
        _lightAt = -1f;
        return FlameStep.Light;
    }
}

/// <summary>Who holds a torch in the left hand, as the host tells everybody: "player:1" burns, "player:0" does not.</summary>
public static class TorchList
{
    public const string Held = "0";
    public const string Burns = "1";

    public static bool IsState(string text) => text is "" or Held or Burns;

    public static string Pack(IEnumerable<(ulong Player, string State)> torches) =>
        string.Join(";", torches.Where(t => t.State is Held or Burns).OrderBy(t => t.Player).Select(t => $"{t.Player.ToString(CultureInfo.InvariantCulture)}:{t.State}"));

    public static Dictionary<ulong, bool> Unpack(string text)
    {
        var torches = new Dictionary<ulong, bool>();
        foreach (var part in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var words = part.Split(':');
            if (words.Length == 2 && ulong.TryParse(words[0], NumberStyles.None, CultureInfo.InvariantCulture, out var player))
                torches[player] = words[1] == Burns;
        }

        return torches;
    }
}
