using System.Globalization;

namespace ExpandedCore;

/// <summary>
/// When a damaged piece of a base gets its next repair. The game repairs in steps (one hit with the repair tool), so every piece saves up
/// credit by the game's clock: the whole health in the hours of the settings. A piece that has to wait for the one below it keeps its credit,
/// so a whole tower is done the set hours after the last damage and not one floor after the other.
/// </summary>
public sealed class RepairPlan
{
    public const int LeastHours = 6;
    public const int MostHours = 12;
    public const int UsualHours = 8;

    private const string Format = "1";
    private const float FirstStep = 0.2f; // Until the first repair shows how much the game really gives.
    private const float SmallestStep = 0.01f;
    private const float Rounding = 0.0005f;

    /// <summary>The kinds of the game that are the base itself. Fires, tents, furniture, traps, decoration and electricity are not.</summary>
    private static readonly HashSet<string> BaseKinds = new()
    {
        "PilarStructure", "RockPilarStructure", "FakePilarStructure",
        "BeamStructure", "AngledBeamStructure", "RockBeamStructure", "FakeBeamStructure", "StrutStructure",
        "FloorStructure", "AngledFloorStructure", "RockFloorStructure", "HalfFloorStructure",
        "WallStructure", "AngledWallStructure", "RockWallStructure",
        "ApexStructure", "OneSidedApexStructure",
        "RampStructure", "StairsStructure", "HalfStairsStructure", "CornerRampStructure", "CornerRampBeamStructure", "SingleStepStructure", "LadderStructure",
        "DoorStructure", "ShutterStructure",
        "FenceStructure", "FencePostStructure", "DeckRailStructure", "DefensiveWallStructure", "DefensiveWallGateStructure",
        "BridgeFloorStructure", "BridgeRopeStructure", "WalkwayStructure",
    };

    private readonly Dictionary<long, float> _credit = new();
    private float _step = FirstStep;

    public int Count => _credit.Count;

    /// <summary>The part of the health one repair gives.</summary>
    public float Step => _step;

    public static bool IsBase(string kind) => BaseKinds.Contains(kind);

    public static long Key(int kind, uint number) => ((long)kind << 32) | number;

    public float CreditOf(long key) => _credit.GetValueOrDefault(key);

    /// <summary>Time went on. Pieces seen for the first time start with nothing, those that are whole or gone are forgotten.</summary>
    /// <param name="missing">Damaged pieces and which part of their health is missing, 0 to 1.</param>
    /// <param name="hours">By the game's clock since the last call. The clock can also be set back.</param>
    public void Pass(IReadOnlyDictionary<long, float> missing, float hours, int fullHours)
    {
        foreach (var gone in _credit.Keys.Where(k => !missing.ContainsKey(k)).ToList())
            _credit.Remove(gone);
        var earned = Math.Max(0f, hours) / Math.Clamp(fullHours, LeastHours, MostHours);
        foreach (var (key, part) in missing)
            _credit[key] = _credit.TryGetValue(key, out var credit) ? Math.Min(part, credit + earned) : 0f;
    }

    public bool Due(long key, float missing) => CreditOf(key) + Rounding >= Math.Min(_step, missing);

    /// <summary>The game repaired a piece.</summary>
    /// <returns>False if nothing changed: something below it has to be whole first.</returns>
    public bool Repaired(long key, float before, float after)
    {
        var got = before - after;
        if (got <= Rounding)
            return false;
        // The last step of a piece may be smaller.
        if (after > Rounding)
            _step = Math.Max(SmallestStep, got);
        _credit[key] = Math.Max(0f, CreditOf(key) - got);
        return true;
    }

    public string Save() => Format + "|" + string.Join(",", _credit.Where(c => c.Value > 0f).Select(c => string.Create(CultureInfo.InvariantCulture, $"{c.Key}:{c.Value:0.###}")));

    /// <summary>A text that cannot be read only costs the waiting time so far.</summary>
    public static RepairPlan Load(string text)
    {
        var plan = new RepairPlan();
        var parts = (text ?? "").Split('|');
        if (parts.Length != 2 || parts[0] != Format)
            return plan;
        foreach (var piece in parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var words = piece.Split(':');
            if (words.Length == 2 && long.TryParse(words[0], out var key) &&
                float.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var credit) && credit is > 0f and <= 1f)
                plan._credit[key] = credit;
        }

        return plan;
    }
}
