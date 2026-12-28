namespace ExpandedCore;

/// <summary>How loud solar panels are for this player.</summary>
public enum SolarHum { AsInGame, Quieter10, Quieter20, Quieter30, Quieter40, Silent }

public static class SolarVolume
{
    public const SolarHum Default = SolarHum.Quieter30;

    public static SolarHum Parse(string text) =>
        Enum.TryParse<SolarHum>(text, true, out var hum) && Enum.IsDefined(hum) ? hum : Default;

    /// <summary>What the game's volume is multiplied with.</summary>
    public static float Factor(SolarHum hum) => hum switch
    {
        SolarHum.AsInGame => 1f,
        SolarHum.Silent => 0f,
        _ => (float)Math.Pow(10.0, -10.0 * (int)hum / 20.0),
    };
}

/// <summary>
/// Keeps the game's own volume of each sound, so that a changed setting does not lower it twice.
/// A volume that is not the one we wrote comes from the game and is its new own volume.
/// </summary>
public sealed class VolumeBook
{
    private const float Same = 0.0005f;
    private readonly Dictionary<IntPtr, (float Game, float Written)> _sounds = new();

    public float Apply(IntPtr sound, float current, float factor)
    {
        var game = _sounds.TryGetValue(sound, out var known) && Math.Abs(current - known.Written) <= Same ? known.Game : current;
        var written = game * factor;
        _sounds[sound] = (game, written);
        return written;
    }

    /// <summary>The game's own volume, or -1 for a sound that was never changed.</summary>
    public float Game(IntPtr sound) => _sounds.TryGetValue(sound, out var known) ? known.Game : -1f;

    public int Count => _sounds.Count;

    public void Clear() => _sounds.Clear();
}
