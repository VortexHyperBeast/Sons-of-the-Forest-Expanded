using System.Globalization;

namespace ExpandedCore;

/// <summary>What became of a camp that asked for help.</summary>
public enum PleaEnd
{
    GoesOn,
    Helped,
    /// <summary>Somebody came, but the attackers were not beaten.</summary>
    Lost,
    Ignored,
}

/// <summary>The ally's camp that is attacked, and by whom.</summary>
/// <param name="Left">Seconds of play that are left, first to come and then to win.</param>
/// <param name="Attackers">Empty until a player is close to the camp.</param>
public sealed record Plea(float X, float Z, int Enemy, float Left, IReadOnlyList<int> Attackers)
{
    public bool Fights => Attackers.Count > 0;

    public string Save() => string.Join("|", new[] { X, Z, Enemy, Left }.Select(n => n.ToString("0.##", CultureInfo.InvariantCulture)).Append(string.Join(",", Attackers)));

    /// <summary>Throws a <see cref="FormatException"/> when it is damaged.</summary>
    public static Plea Read(IReadOnlyList<string> cells)
    {
        float Number(int i) => float.Parse(cells[i], CultureInfo.InvariantCulture) is var n && float.IsFinite(n) ? n : throw new FormatException();
        return new Plea(Number(0), Number(1), int.Parse(cells[2], CultureInfo.InvariantCulture), Math.Clamp(Number(3), 0f, PleaRules.Waits),
            cells[4].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(id => int.Parse(id, CultureInfo.InvariantCulture)).Take(PleaRules.MostAttackers).ToList());
    }
}

/// <summary>Allies call for help too: rivals attack one of their camps. Times are hours of the game or seconds of play.</summary>
public static class PleaRules
{
    /// <summary>Hours after the alliance began, or after the last time.</summary>
    public const float FirstAfter = 48f, Every = 96f;
    /// <summary>Seconds. Sleeping does not make them pass, so nobody misses it in bed.</summary>
    public const float Waits = 900f, FightLasts = 480f;
    /// <summary>Metres from a player: a camp next to them needs no message, one at the other end of the island is no fair wish.</summary>
    public const float Nearest = 120f, Furthest = 1200f;
    public const float BeginsWithin = 95f;
    private const float LeftBehind = 220f;
    public const int Defenders = 2, MostAttackers = 7;
    /// <summary>Whoever is this far from the camp, with no player near him, has given up.</summary>
    public const float GaveUp = 100f;

    /// <summary>Whoever is this close to the camp when the fight begins counts as somebody who came.</summary>
    public const float CameWithin = 200f;

    /// <summary>A few more against several players: with their two defenders four players had an easy time against six.</summary>
    public static int Attackers(int players) => players switch { <= 1 => 3, 2 => 4, 3 => 6, _ => MostAttackers };

    /// <param name="distances">From each camp to the player who is nearest to it.</param>
    /// <returns>The number of the camp that asks, -1 for none.</returns>
    public static int Camp(IReadOnlyList<float> distances) =>
        Enumerable.Range(0, distances.Count).Where(i => distances[i] is >= Nearest and <= Furthest).OrderBy(i => distances[i]).Append(-1).First();

    /// <param name="standing">Attackers who still fight.</param>
    /// <param name="player">Metres from the camp to the nearest player.</param>
    public static PleaEnd Judge(bool fights, int standing, float left, float player)
    {
        if (!fights)
            return left <= 0f ? PleaEnd.Ignored : PleaEnd.GoesOn;
        if (standing == 0)
            return PleaEnd.Helped;
        return left <= 0f || player > LeftBehind ? PleaEnd.Lost : PleaEnd.GoesOn;
    }
}
