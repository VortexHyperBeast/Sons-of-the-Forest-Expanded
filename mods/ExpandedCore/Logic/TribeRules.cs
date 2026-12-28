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
    public static float ScaredByKill(float nerves, bool rallied, bool headOrCruel) => (headOrCruel ? 38f : 28f) * nerves * (rallied ? 0.5f : 1f);

    public static float ScaredByArmour(float armour, float nerves, bool rallied) => armour < 0.1f ? 0f : 35f * armour * nerves * (rallied ? 0.5f : 1f);

    /// <summary>What he feels at once because of the stories he knows.</summary>
    public static float ScaredByStories(float tribeFear, float nerves) => tribeFear < 15f ? 0f : 0.5f * tribeFear * nerves;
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

    public static float SecondsToGetHome(float metres) => Math.Clamp(metres / WalksHome, 20f, 600f);

    /// <summary>How likely a raid does not come at all, 0 to 1. The game's own anger is not touched, it only ever rises.</summary>
    public static float StaysAway(float fear, float hatred) => fear < Matters ? 0f : MoodOf(fear, hatred) == Mood.AfraidAndHateful ? 0.5f * fear / 100f : 0.8f * fear / 100f;

    /// <summary>Afraid and hateful: rare raids, but large ones.</summary>
    public static int RaidSize(int size, float fear, float hatred) => size <= 0 ? size : MoodOf(fear, hatred) switch
    {
        Mood.AfraidAndHateful => size + Math.Clamp((int)MathF.Ceiling(size * 0.6f), 1, 4),
        Mood.Hateful => size + Math.Clamp((int)MathF.Ceiling(size * 0.3f), 1, 2),
        _ => size,
    };
}
