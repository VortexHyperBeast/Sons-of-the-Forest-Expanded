namespace ExpandedCore;

/// <summary>What can happen on the island now and then. The numbers are saved in worlds: never change them.</summary>
public enum Happening
{
    None = 0,
    /// <summary>A crate lies somewhere, and cannibals want it too.</summary>
    Supplies = 1,
    /// <summary>A tribe that tolerates the players asks for things.</summary>
    Wish = 2,
    /// <summary>A tribe that hates the players storms their base in three waves.</summary>
    Siege = 3,
}

public enum HappeningEnd
{
    GoesOn,
    Won,
    Lost,
    Ignored,
}

/// <summary>What a siege does next.</summary>
public enum SiegeStep
{
    Waits,
    /// <summary>A wave is beaten: the next one comes sooner.</summary>
    Hurries,
    NextWave,
    Won,
    Lost,
}

/// <summary>
/// When something happens on the island, how hard it is, and how long there is time. Hours are hours of the game, seconds are seconds of play.
/// </summary>
public static class EventRules
{
    /// <summary>Days before the first one, and between two of them: any time between these.</summary>
    public const float LeastDays = 3f, MostDays = 10f;
    /// <summary>When only the one that was last is possible, it takes this many hours longer until it comes again.</summary>
    public const float RepeatsAfter = 72f;
    /// <summary>A chosen one that cannot begin, such as a siege of players without a base, makes room for another one after this many hours.</summary>
    public const float WaitsToBegin = 48f;

    /// <summary>Metres from the nearest player.</summary>
    public const float SuppliesNearest = 300f, SuppliesFurthest = 1200f, CampNearest = 120f, CampFurthest = 1200f;
    public const float SuppliesLast = 24f, WishLasts = 48f;
    /// <summary>Whoever is this close to the crate meets the others who want it.</summary>
    public const float GuardsWithin = 95f;
    /// <summary>From here on the map shows the right place, before only the area.</summary>
    public const float FoundWithin = 95f;
    /// <summary>The picture on the map is this far beside the crate.</summary>
    public const float Rough = 70f;

    public const int Waves = 3;
    /// <summary>Never more enemies of an event at the same time: each one costs frames.</summary>
    public const int MostAlive = 10;
    public const float Prepares = 300f, BetweenWaves = 180f, AfterBeaten = 25f, LastWave = 600f;
    /// <summary>Metres from the base and seconds: whoever leaves it that long has given it up.</summary>
    public const float LeavesBase = 220f, LeavesFor = 60f;
    /// <summary>It begins in the evening.</summary>
    public const float DuskFrom = 17.5f, DuskTo = 21.5f;

    /// <param name="chance">0 to 1.</param>
    public static float Gap(float chance) => (LeastDays + (MostDays - LeastDays) * Math.Clamp(chance, 0f, 1f)) * 24f;

    /// <summary>In a new world between day 3 and day 10. In an older one a whole gap later.</summary>
    /// <param name="days">Days that have passed.</param>
    public static float First(int days, float hours, float chance) => days >= LeastDays ? hours + Gap(chance) : hours + Gap(chance) - days * 24f;

    /// <summary>Never the same twice in a row, unless nothing else has been possible for some days.</summary>
    /// <param name="able">Those that could happen.</param>
    /// <param name="overdue">Hours since something should have happened.</param>
    /// <param name="chance">0 to 1.</param>
    public static Happening Choose(IEnumerable<Happening> able, Happening last, float overdue, float chance)
    {
        var all = able.Where(h => h != Happening.None).Distinct().OrderBy(h => h).ToList();
        var fresh = all.Where(h => h != last).ToList();
        if (fresh.Count == 0 && overdue >= RepeatsAfter)
            fresh = all;
        return fresh.Count == 0 ? Happening.None : fresh[Math.Clamp((int)(chance * fresh.Count), 0, fresh.Count - 1)];
    }

    /// <summary>
    /// Hours that count for a time limit. While players sleep the hours fly by, but nobody should miss something in bed: a day that is shorter
    /// than 20 minutes is no day of play.
    /// </summary>
    /// <param name="hours">What the clock of the world did.</param>
    /// <param name="seconds">What really went by.</param>
    public static float Passed(float hours, float seconds) => Math.Clamp(hours, 0f, Math.Max(0f, seconds) * 0.02f);

    public static bool IsDusk(float hourOfDay) => hourOfDay is >= DuskFrom and < DuskTo;

    private static int Group(int players) => Math.Clamp(players, 1, 4);

    /// <summary>How many want the crate too.</summary>
    public static int Guards(int players) => Group(players) + 2;

    /// <summary>More of them against more players, never tougher ones. The big one of the last wave is one of these.</summary>
    /// <param name="wave">1 to 3.</param>
    /// <param name="alive">Those of the waves before who still stand.</param>
    public static int Wave(int wave, int players, int alive) => Math.Clamp(Group(players) + Math.Clamp(wave, 1, Waves), 0, Math.Max(0, MostAlive - alive));

    /// <param name="waves">How many have come.</param>
    /// <param name="left">Seconds until the next one, after the last one until they give up.</param>
    /// <param name="standing">Enemies who still fight.</param>
    /// <param name="away">Seconds in which nobody was at the base.</param>
    public static SiegeStep Siege(int waves, float left, int standing, float away)
    {
        if (waves > 0 && away >= LeavesFor)
            return SiegeStep.Lost;
        if (waves >= Waves)
            return standing == 0 ? SiegeStep.Won : left <= 0f ? SiegeStep.Lost : SiegeStep.Waits;
        if (left <= 0f)
            return SiegeStep.NextWave;
        return waves > 0 && standing == 0 && left > AfterBeaten ? SiegeStep.Hurries : SiegeStep.Waits;
    }

    /// <summary>Beside the real place, the same on every look.</summary>
    public static (float X, float Z) Area(float x, float z, int number)
    {
        var angle = number * 2.4f;
        return (x + Rough * MathF.Cos(angle), z + Rough * MathF.Sin(angle));
    }
}

/// <summary>What a tribe may ask for. Only things that every group can get by this day.</summary>
public static class WishList
{
    private const int Meat = 433, Fish = 436, Pills = 437, Cloth = 415, Hide = 472, Bone = 405, Canned = 434, Vodka = 414;

    /// <param name="chance">0 to 1.</param>
    /// <returns>Items and how many of them.</returns>
    public static IReadOnlyList<Loot> Pick(int players, int days, float chance)
    {
        var more = Math.Clamp(players, 1, 4);
        var wishes = new List<Loot[]>
        {
            new[] { new Loot(Meat, 6 + 2 * more) },
            new[] { new Loot(Fish, 4 + 2 * more) },
            new[] { new Loot(Hide, 1 + more), new Loot(Bone, 6 + 2 * more) },
        };
        if (days >= 4)
        {
            wishes.Add(new[] { new Loot(Pills, 1 + more), new Loot(Cloth, 4 + 2 * more) });
            wishes.Add(new[] { new Loot(Canned, 3 + more), new Loot(Vodka, more) });
        }

        return wishes[Math.Clamp((int)(chance * wishes.Count), 0, wishes.Count - 1)];
    }
}
