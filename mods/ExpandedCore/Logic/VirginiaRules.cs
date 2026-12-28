namespace ExpandedCore;

/// <summary>An enemy as Virginia sees it.</summary>
/// <param name="Aware">It fights already.</param>
/// <param name="Afraid">It runs away.</param>
/// <param name="ToDowned">Metres to the player on the ground she guards, negative when there is none.</param>
/// <param name="BlockedFor">Seconds without a free line to it.</param>
public readonly record struct Threat(float Distance, bool Aware, bool Afraid, bool AttacksPlayer, bool AttacksHer, float ToDowned, float BlockedFor, bool Current);

/// <summary>Whom Virginia shoots at, how well and how often.</summary>
public static class VirginiaRules
{
    public const int Pistol = 355;
    public const int Shotgun = 358;
    public const float SeesAt = 45f;
    public const float MaxHealth = 200f; // About twice a player.
    public const float FightsAbove = 0.6f; // After she was down she rests until then.
    public const float FriendlyFire = 0.1f;

    private const float WakesAt = 15f; // Enemies that know nothing yet are left alone, she starts no fights.
    private const float LetsGoAt = 8f;
    private const float ShotgunNear = 10f;
    private const float GuardRadius = 20f;

    public const float HearsAt = 40f; // A shout, not a word.

    public static string OrderText(bool hold) => hold ? "hold" : "free";

    /// <returns>True: she may not shoot. Null: this is no order.</returns>
    public static bool? OrderOf(string text) => text switch { "hold" => true, "free" => false, _ => null };

    public const float FeelsUntil = 70f;
    public const float FeelsAgain = 240f; // Seconds until she says it again.

    /// <summary>She feels enemies before anybody sees them. Is one close already, everybody knows, and she says nothing.</summary>
    public static bool IsUneasy(IEnumerable<float> distances)
    {
        var nearest = distances.DefaultIfEmpty(float.MaxValue).Min();
        return nearest is >= SeesAt * 0.75f and <= FeelsUntil;
    }

    private static readonly string[] ShootWords = { "shoot", "shot", "fire", "pistol", "gun" };
    private static readonly string[] OtherWords = { "firepit", "campfire", "onfire", "burn", "react", "death", "die", "reload", "emote", "give", "gift", "equip", "pickup", "drop", "scared", "flee", "sit", "warm" };

    /// <returns>The highest one is her target, 0 or less is no target.</returns>
    public static float Score(Threat threat)
    {
        if (threat.Distance > SeesAt || (threat.Afraid && threat.Distance > LetsGoAt))
            return 0f;
        var danger = threat.AttacksPlayer || threat.AttacksHer || threat.ToDowned is >= 0f and < GuardRadius;
        if (!danger && !threat.Aware && threat.Distance > WakesAt)
            return 0f;
        var score = 100f - threat.Distance;
        if (threat.ToDowned >= 0f)
            score += 2f * Math.Max(0f, GuardRadius - threat.ToDowned) + (threat.ToDowned < GuardRadius ? 60f : 0f);
        if (threat.AttacksPlayer)
            score += 40f;
        else if (threat.AttacksHer)
            score += 25f;
        if (threat.Current)
            score += 15f; // Not back and forth between two.
        if (threat.BlockedFor > 2f)
            score -= 90f;
        return Math.Max(score, 1f);
    }

    /// <summary>The better one of the guns she has.</summary>
    public static int Gun(bool pistol, bool shotgun, float distance) =>
        shotgun && (!pistol || distance < ShotgunNear) ? Shotgun : pistol ? Pistol : 0;

    /// <summary>Seconds between two shots.</summary>
    public static float Rest(int gun) => gun == Shotgun ? 1.3f : 0.7f;

    /// <param name="trust">How much she likes the players, from 0.</param>
    public static float HeadChance(int trust, float distance) =>
        Math.Clamp(0.15f + 0.08f * Math.Clamp(trust, 0, 4) - distance * 0.006f, 0.03f, 0.45f);

    /// <summary>How far a shot may be off, in metres at the target.</summary>
    public static float Spread(int trust, float distance) => distance * (0.022f - 0.002f * Math.Clamp(trust, 0, 4));

    /// <summary>The gun of an animation such as "AimAndFirePistol", 0 when it is something else.</summary>
    public static int GunOf(string name) => !SoundsLikeShooting(name) ? 0
        : name.Contains("shotgun", StringComparison.OrdinalIgnoreCase) ? Shotgun
        : name.Contains("pistol", StringComparison.OrdinalIgnoreCase) ? Pistol : 0;

    /// <summary>Does the name of a group or animation of the game sound like shooting?</summary>
    public static bool SoundsLikeShooting(string name)
    {
        var text = (name ?? "").ToLowerInvariant().Replace(" ", "").Replace("_", "");
        return ShootWords.Any(text.Contains) && !OtherWords.Any(text.Contains);
    }

    /// <summary>Metres between a point and the way of a bullet that ends <paramref name="length"/> metres away.</summary>
    public static float DistanceToLine((float X, float Y, float Z) from, (float X, float Y, float Z) direction, float length, (float X, float Y, float Z) point)
    {
        var (x, y, z) = (point.X - from.X, point.Y - from.Y, point.Z - from.Z);
        var along = Math.Clamp(x * direction.X + y * direction.Y + z * direction.Z, 0f, length);
        (x, y, z) = (x - direction.X * along, y - direction.Y * along, z - direction.Z * along);
        return MathF.Sqrt(x * x + y * y + z * z);
    }
}

public enum FallStep { None, HelpedUp, UpAlone }

/// <summary>Virginia on the ground: when she gets up again and what it costs her.</summary>
public sealed class Fall
{
    public const float HelpTime = 5f;
    public const float AloneTime = 180f;
    public const float HelpedHealth = 0.5f;
    public const float AloneHealth = 0.35f; // The game lets her stand up from about 30 points on.

    private const float LosesPerFall = 0.25f;
    private const float LowestMax = 0.5f;

    private float _since;
    private float _helpSince = -1f;

    public bool Down { get; private set; }
    public int Day { get; private set; }
    public int FallsToday { get; private set; }

    /// <summary>Part of her full health she can have today.</summary>
    public float MaxFactor => Math.Max(LowestMax, 1f - LosesPerFall * FallsToday);

    /// <summary>0 to 1: how far she is helped up.</summary>
    public float Help(float now) => _helpSince < 0f ? 0f : Math.Clamp((now - _helpSince) / HelpTime, 0f, 1f);

    public void NewDay(int day)
    {
        if (day == Day)
            return;
        Day = day;
        FallsToday = 0;
    }

    /// <param name="again">Loaded while on the ground: counted already.</param>
    public void GoDown(float now, bool again = false)
    {
        if (Down)
            return;
        Down = true;
        _since = now;
        _helpSince = -1f;
        if (!again)
            FallsToday++;
    }

    /// <param name="helperNear">A player who can help stands next to her.</param>
    public FallStep Next(float now, bool helperNear)
    {
        if (!Down)
            return FallStep.None;
        if (!helperNear)
            _helpSince = -1f;
        else if (_helpSince < 0f)
            _helpSince = now;
        if (helperNear && now - _helpSince >= HelpTime)
            return FallStep.HelpedUp;
        return now - _since >= AloneTime ? FallStep.UpAlone : FallStep.None;
    }

    public void GetUp()
    {
        Down = false;
        _helpSince = -1f;
    }

    public void Reset() => (Down, Day, FallsToday, _helpSince) = (false, 0, 0, -1f);

    public override string ToString() => FormattableString.Invariant($"{Day};{FallsToday}");

    public void Read(string text)
    {
        var parts = (text ?? "").Split(';');
        if (parts.Length == 2 && int.TryParse(parts[0], out var day) && int.TryParse(parts[1], out var falls) && falls >= 0)
            (Day, FallsToday) = (day, falls);
    }
}
