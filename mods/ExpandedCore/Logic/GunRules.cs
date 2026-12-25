namespace ExpandedCore;

public enum Gun { None, Bullet, HeavyBullet, Buckshot, Slug }

public enum Zone { Body, Head, Arm, Leg }

public enum Victim { Other, Cannibal, BigCannibal, SmallMutant, BigMutant, Boss }

/// <summary>What a hit does, as a share of the victim's full health.</summary>
public static class GunRules
{
    /// <summary>A share that kills whatever the victim has left.</summary>
    public const float Kill = 10f;

    private const float ArmourLetsThrough = 0.35f; // About one extra shot, the piece itself is gone.
    private const float ArmPart = 0.7f;
    private const float LegPart = 0.5f;
    private const float BlastFull = 8f;
    private const float BlastWeak = 30f;
    private const float BlastWeakPart = 0.15f;

    private static readonly string[] HeadWords = { "head", "neck", "face", "skull", "jaw", "helmet" };
    private static readonly string[] LegWords = { "leg", "foot", "feet", "thigh", "knee", "calf", "shin" };
    private static readonly string[] ArmWords = { "arm", "hand", "elbow", "wrist" };
    private static readonly string[] FallWords = { "slip and fall", "slipandfall", "trip and fall", "tripandfall" };

    /// <param name="impactType">The game's ImpactType.</param>
    /// <param name="projectileType">The game's ImpactProjectileType.</param>
    public static Gun GunOf(int impactType, int projectileType)
    {
        const int projectile = 1;
        if (impactType != projectile)
            return Gun.None;
        return projectileType switch
        {
            1 => Gun.Bullet,
            3 => Gun.Buckshot,
            6 => Gun.HeavyBullet,
            7 => Gun.Slug,
            _ => Gun.None, // Arrows, spears, stun gun.
        };
    }

    /// <summary>Those with about twice the health, by the game's name of their type.</summary>
    public static bool IsBig(string type) => type is "HeavyMale" or "FacelessMale" or "FatMale" or "FatFemale";

    /// <summary>
    /// The game's own damage counts when it is higher, but not for a leg or armour: it makes five times as much of a hit
    /// on somebody who is not in a fight, a leg shot is there to spare him, and armour costs one shot more.
    /// </summary>
    public static float Damage(float share, Zone zone, bool armoured, float game, float maxHealth) =>
        zone == Zone.Leg || armoured ? share * maxHealth : Math.Max(game, share * maxHealth);

    /// <summary>States, by the game's name, in which a leg shot brings him to the ground.</summary>
    public static bool CanFall(string state) => state is "Combat" or "World" or "Stalking" or "LeaveCombat" or "Hit" or "Default";

    public static bool SoundsLikeFalling(string name)
    {
        var text = (name ?? "").ToLowerInvariant();
        return FallWords.Any(text.Contains);
    }

    public static bool SoundsLikeBlast(string name) => (name ?? "").Contains("hit explosion", StringComparison.OrdinalIgnoreCase);

    /// <summary>The first name that says something counts.</summary>
    public static Zone ZoneOf(params string[] names)
    {
        foreach (var name in names)
        {
            // "Armour" is not an arm.
            var text = (name ?? "").ToLowerInvariant().Replace("armour", "").Replace("armor", "").Replace("armature", "");
            if (HeadWords.Any(text.Contains))
                return Zone.Head;
            if (LegWords.Any(text.Contains))
                return Zone.Leg;
            if (ArmWords.Any(text.Contains))
                return Zone.Arm;
        }

        return Zone.Body;
    }

    /// <returns>0 leaves the hit to the game.</returns>
    public static float Share(Gun gun, Zone zone, Victim victim, bool armoured, float distance)
    {
        if (gun == Gun.None || victim is Victim.Other or Victim.Boss)
            return 0f;
        var fade = gun == Gun.Buckshot ? Fade(distance) : 1f;
        if (zone == Zone.Head)
            return victim == Victim.BigMutant ? HeadOfBigMutant(gun) * fade : Kill;
        if (victim == Victim.BigMutant)
            return 0f;
        var part = zone switch { Zone.Leg => LegPart, Zone.Arm => ArmPart, _ => 1f };
        return Body(gun, victim == Victim.BigCannibal) * part * fade * (armoured ? ArmourLetsThrough : 1f);
    }

    private static float Body(Gun gun, bool big) => gun switch
    {
        Gun.Bullet => big ? 0.28f : 0.55f,
        Gun.HeavyBullet => big ? 0.51f : 1.01f,
        _ => big ? 0.6f : 1.01f,
    };

    private static float HeadOfBigMutant(Gun gun) => gun == Gun.Bullet ? 0.2f : 0.35f;

    /// <summary>Full up close, then less and less.</summary>
    private static float Fade(float distance) =>
        1f - (1f - BlastWeakPart) * Math.Clamp((distance - BlastFull) / (BlastWeak - BlastFull), 0f, 1f);
}

/// <summary>
/// One shotgun blast is many hits. Its damage is counted once, however many pellets arrive; a pellet in a better place adds the rest.
/// </summary>
public sealed class Blasts
{
    private const float Together = 0.3f; // Below the time between two shots, above the jitter of the network.

    private readonly Dictionary<(int Victim, int Shooter), (float Since, float Share)> _given = new();

    public float Add(int victim, int shooter, float share, float now)
    {
        if (!_given.TryGetValue((victim, shooter), out var blast) || now - blast.Since > Together)
        {
            // Old blasts are only useless, never wrong.
            if (_given.Count > 50)
                _given.Clear();
            blast = (now, 0f);
        }

        _given[(victim, shooter)] = (blast.Since, Math.Max(blast.Share, share));
        return Math.Max(0f, share - blast.Share);
    }

    public void Clear() => _given.Clear();
}
