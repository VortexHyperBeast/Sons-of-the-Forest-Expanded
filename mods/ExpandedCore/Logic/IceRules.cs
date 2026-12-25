using System.Globalization;

namespace ExpandedCore;

/// <summary>
/// When a water collector thaws and freezes again. A burning fire near it melts its ice after a while; when the fire is
/// gone, it freezes again after a longer while. Only ice the mod melted is ever frozen by the mod, and only in winter.
/// </summary>
public static class IceRules
{
    public const float MeltSeconds = 45f;
    public const float RefreezeSeconds = 120f;
    /// <summary>A collector that thawed by a fire is full after this long in snowfall.</summary>
    public const float FillSeconds = 600f;
    public const float FireRange = 4f;

    public enum Change
    {
        None,
        Thaw,
        Freeze,
    }

    public sealed class Ice
    {
        /// <summary>The mod melted it and it has not frozen again.</summary>
        public bool Melted;
        public float Melting;
        public float Cooling;
        /// <summary>Water at the last look, below 0 before the first.</summary>
        public float Volume = -1f;
    }

    /// <summary>The water after some time of snowfall. Nothing is added when the game itself collected something since the last look.</summary>
    public static float Snow(float volume, float previous, float max, float seconds) =>
        previous < 0f || volume > previous + 0.0001f || volume >= max ? volume : Math.Min(max, volume + max * seconds / FillSeconds);

    public static Change Step(Ice ice, float seconds, bool winter, bool fire, bool frozen)
    {
        if (!winter)
        {
            // The game thaws everything by itself. Freezing now would leave ice in summer.
            ice.Melted = false;
            ice.Melting = ice.Cooling = 0f;
            return Change.None;
        }

        // The game froze it again, for example while loading the world: what was melted stays melted.
        if (ice.Melted && frozen)
            return Change.Thaw;

        if (fire)
        {
            ice.Cooling = 0f;
            if (!frozen)
                return Change.None;
            ice.Melting += seconds;
            if (ice.Melting < MeltSeconds)
                return Change.None;
            ice.Melting = 0f;
            ice.Melted = true;
            return Change.Thaw;
        }

        ice.Melting = Math.Max(0f, ice.Melting - seconds);
        if (!ice.Melted)
            return Change.None;
        ice.Cooling += seconds;
        if (ice.Cooling < RefreezeSeconds)
            return Change.None;
        ice.Cooling = 0f;
        ice.Melted = false;
        return Change.Freeze;
    }

    /// <summary>Names a collector by where it stands, to find it again in a saved world.</summary>
    public static string Key(float x, float y, float z) => string.Create(CultureInfo.InvariantCulture, $"{x:0.0},{y:0.0},{z:0.0}");

    public static string Write(IEnumerable<KeyValuePair<string, Ice>> all) =>
        string.Join(';', all.Where(i => i.Value.Melted).Select(i => i.Key).OrderBy(k => k, StringComparer.Ordinal));

    public static Dictionary<string, Ice> Read(string text) =>
        (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Distinct().ToDictionary(k => k, _ => new Ice { Melted = true });
}
