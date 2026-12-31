namespace ExpandedCore;

public enum Mood
{
    Calm,
    Afraid,
    Hateful,
    AfraidAndHateful,
}

/// <summary>What one cannibal saw one player do. Only this reaches his tribe.</summary>
public sealed class Story
{
    public int Kills;
    /// <summary>Killed somebody who ran away.</summary>
    public int Cruel;
    /// <summary>Killed in their own village.</summary>
    public int AtHome;
    /// <summary>0 to 1, the strongest he saw.</summary>
    public float Armour;

    public bool Empty => Kills == 0 && Cruel == 0 && AtHome == 0 && Armour <= 0f;

    /// <summary>Sharp for cruelty, small for a fair fight.</summary>
    public float Fear => Math.Min(100f, 20f * Kills + 30f * Armour);
    public float Hatred => Math.Min(100f, 6f * Kills + 25f * Cruel + 15f * AtHome);
}

/// <summary>How afraid somebody gets, who runs home, and what a tribe's opinion changes. All numbers are 0 to 100 unless said otherwise.</summary>
public static class TribeRules
{
    public const float Matters = 35f;
    private const float FearHalvesAfter = 72f; // Hours of the game.
    private const float HatredHalvesAfter = 120f;
    private const float WalksHome = 3.5f; // Metres per second.

    public static Mood MoodOf(float fear, float hatred) =>
        fear >= Matters ? hatred >= Matters ? Mood.AfraidAndHateful : Mood.Afraid : hatred >= Matters ? Mood.Hateful : Mood.Calm;

    public static float FadeFear(float fear, float hours) => Fade(fear, hours, FearHalvesAfter);
    public static float FadeHatred(float hatred, float hours) => Fade(hatred, hours, HatredHalvesAfter);

    private static float Fade(float value, float hours, float half) => hours <= 0f ? value : value * MathF.Pow(2f, -hours / half);

    /// <summary>The more they know already, the less a new story adds.</summary>
    public static float Add(float old, float more) => Math.Clamp(old + more * (1f - old / 100f), 0f, 100f);

    /// <summary>How easily he is scared. Big ones hardly are.</summary>
    /// <param name="cowardice">The game's own trait.</param>
    public static float Nerves(bool brute, float cowardice) => brute ? 0.3f : 0.7f + 0.6f * Math.Clamp(cowardice, 0f, 100f) / 100f;

    /// <param name="rallied">A big one stands near and gives courage.</param>
    /// <param name="players">How many players fight them here. Several kill faster, so each death says less: otherwise a raid runs before it has begun.</param>
    public static float ScaredByKill(float nerves, bool rallied, bool headOrCruel, int players) =>
        (headOrCruel ? 38f : 28f) * nerves * (rallied ? 0.5f : 1f) / (1f + 0.35f * (Math.Clamp(players, 1, 4) - 1));

    public static float ScaredByArmour(float armour, float nerves, bool rallied) => armour < 0.1f ? 0f : 35f * armour * nerves * (rallied ? 0.5f : 1f);

    /// <summary>He looks at one player after the other: only the strongest one counts, four players do not scare four times.</summary>
    /// <param name="before">The strongest armour he has seen so far.</param>
    public static float ScaredByMoreArmour(float armour, float before, float nerves, bool rallied) =>
        Math.Max(0f, ScaredByArmour(armour, nerves, rallied) - ScaredByArmour(before, nerves, rallied));

    /// <summary>What he feels at once because of the stories he knows. Whoever hates the players comes in spite of his fear.</summary>
    public static float ScaredByStories(float tribeFear, float tribeHatred, float nerves) => tribeFear < 15f ? 0f : 0.5f * tribeFear * nerves * (1f - 0.5f * Math.Clamp(tribeHatred, 0f, 100f) / 100f);
    public static float AngryByStories(float tribeHatred) => tribeHatred < 15f ? 0f : 0.4f * tribeHatred;

    public const float Witnesses = 45f;
    private const float Hears = 12f;
    private const float KnowsWithin = 30f;
    private const float Remembers = 15f;

    /// <summary>
    /// Whether he notices a kill this many metres away: he hears it, sees the killer, or knows of the killer already, because he
    /// fights or saw him a moment ago, and only has his back turned. Far off or without knowing of anybody he misses it.
    /// </summary>
    public static bool Notices(float distance, bool sees, float sinceSeen, bool fights) =>
        distance <= Hears || (sees && distance <= Witnesses) || (distance <= KnowsWithin && (fights || sinceSeen <= Remembers));

    /// <summary>How likely somebody who saw a kill runs home, 0 to 1.</summary>
    public static float RunsAfterKill(int killsSeen, float armour, bool alone, bool brute) =>
        brute || killsSeen <= 0 ? 0f : Math.Clamp(0.15f + 0.2f * killsSeen + 0.3f * armour + (alone ? 0.25f : 0f), 0f, 0.9f);

    /// <summary>How likely he runs only because of who he sees, 0 to 1: strong armour on somebody they fear, or alone against somebody they fear.</summary>
    public static float RunsOnSight(float armour, float tribeFear, float tribeHatred, bool alone, bool brute)
    {
        if (brute || tribeFear < Matters)
            return 0f;
        var chance = (tribeFear - 0.5f * tribeHatred) / 100f * (alone ? 0.9f : 0.3f);
        return Math.Clamp(chance + (armour >= 0.35f ? 0.35f * armour : 0f), 0f, 0.85f);
    }

    /// <summary>The same for the next player he sees, so that several players do not roll the dice several times.</summary>
    /// <param name="before">The highest chance so far.</param>
    public static float RunsAfterAll(float chance, float before) => chance <= before ? 0f : (chance - before) / (1f - before);

    public static float SecondsToGetHome(float metres) => Math.Clamp(metres / WalksHome, 20f, 600f);

    /// <summary>How likely a raid does not come at all, 0 to 1. The game's own anger is not touched, it only ever rises.</summary>
    public static float StaysAway(float fear, float hatred) => fear < Matters ? 0f : MoodOf(fear, hatred) == Mood.AfraidAndHateful ? 0.5f * fear / 100f : 0.8f * fear / 100f;

    /// <summary>So many come at most, unless the game itself sends more.</summary>
    public const int LargestRaid = 14;
    private const float PerPlayer = 0.25f;
    public const float Together = 120f;

    /// <summary>
    /// The game sends more raids against several players, but never larger ones. Here a quarter more come for each further player who is there.
    /// Hatred brings a few on top, afraid and hateful tribes come rarely but with the most. One player alone meets at most two more.
    /// </summary>
    /// <param name="players">See <see cref="PlayersTogether"/>.</param>
    public static int RaidSize(int size, int players, float fear, float hatred)
    {
        if (size <= 0)
            return size;
        players = Math.Clamp(players, 1, 4);
        var more = MoodOf(fear, hatred) switch
        {
            Mood.AfraidAndHateful => Math.Clamp((int)MathF.Ceiling(size * 0.6f), 1, Math.Min(players + 1, 4)),
            Mood.Hateful => Math.Clamp((int)MathF.Ceiling(size * 0.3f), 1, Math.Min(players, 2)),
            _ => 0,
        };
        return Math.Max(size, Math.Min(LargestRaid, (int)MathF.Round(size * (1f + PerPlayer * (players - 1)), MidpointRounding.AwayFromZero) + more));
    }

    /// <summary>How many players a raid has to deal with. Nobody knows to whom it goes, so it is the average over the players: somebody far from the others makes it smaller.</summary>
    public static int PlayersTogether(IReadOnlyList<(float X, float Z)> players)
    {
        var sum = 0;
        foreach (var player in players)
            foreach (var other in players)
                sum += Tactics.Distance(player.X, player.Z, other.X, other.Z) <= Together ? 1 : 0;
        return players.Count == 0 ? 1 : Math.Max(1, sum / players.Count);
    }
}
