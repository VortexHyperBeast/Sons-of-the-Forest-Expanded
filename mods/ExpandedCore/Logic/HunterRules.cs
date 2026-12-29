using System.Globalization;

namespace ExpandedCore;

/// <summary>How the players like to kill.</summary>
public enum Habit
{
    None,
    FromAfar,
    UpClose,
    Traps,
}

/// <summary>Cannibals look for a player they lost, answer what players always do, and get around obstacles. They never know more than they saw.</summary>
public static class HunterRules
{
    public const float SearchesFor = 60f;
    public const float LooksFor = 4f;
    public const float Arrived = 2.5f;
    /// <summary>A kill from further away than this was a shot or a throw.</summary>
    public const float FarKill = 8f;
    /// <summary>So close he knows where the player is whom he goes for, also behind a tree.</summary>
    public const float Feels = 15f;
    /// <summary>The same for one who is looking for a player.</summary>
    public const float Finds = 7f;
    /// <summary>Seconds without a sign of the player until they begin to look.</summary>
    public const float LooksAfter = 2.5f;
    public const float HidesFrom = 8f;
    public const float HidesFor = 5f;
    public const float CoverWithin = 14f;
    /// <summary>Seconds somebody gets for a way before he gives it up: ways are longer than the straight line, and he does not start at once.</summary>
    public static float TimeFor(float metres, float speed) => 6f + 1.6f * metres / Math.Max(0.5f, speed);

    private const float Ahead = 18f;
    private const float Aside = 14f;

    public static int Searchers(Cunning level) => level switch { Cunning.Off => 0, Cunning.Normal => 1, Cunning.Smart => 2, _ => 3 };

    /// <summary>Where one of them looks, in this order: the last place first, then on where the player went, then beside it.</summary>
    /// <param name="number">Which of the searchers, from 0. Each begins somewhere else.</param>
    public static List<(float X, float Z)> Points(float x, float z, float headX, float headZ, int number)
    {
        var length = MathF.Sqrt(headX * headX + headZ * headZ);
        var (forwardX, forwardZ) = length < 0.1f ? (0f, 1f) : (headX / length, headZ / length);
        var last = (x, z);
        var on = (x + forwardX * Ahead, z + forwardZ * Ahead);
        var left = (x - forwardZ * Aside + forwardX * 6f, z + forwardX * Aside + forwardZ * 6f);
        var right = (x + forwardZ * Aside + forwardX * 6f, z - forwardX * Aside + forwardZ * 6f);
        return (number % 3) switch
        {
            0 => new List<(float, float)> { last, on, left },
            1 => new List<(float, float)> { on, right, last },
            _ => new List<(float, float)> { left, last, right },
        };
    }

    /// <summary>Behind this tree, seen from the player.</summary>
    public static (float X, float Z) Behind(float treeX, float treeZ, float playerX, float playerZ)
    {
        var (x, z) = (treeX - playerX, treeZ - playerZ);
        var length = Math.Max(0.1f, MathF.Sqrt(x * x + z * z));
        return (treeX + x / length * 1.3f, treeZ + z / length * 1.3f);
    }

    /// <summary>A way around: a little forward and far to one side.</summary>
    public static (float X, float Z) Around(float x, float z, float goalX, float goalZ, bool left)
    {
        var angle = MathF.Atan2(goalX - x, goalZ - z) + (left ? -1f : 1f) * 75f * MathF.PI / 180f;
        return (x + 7f * MathF.Sin(angle), z + 7f * MathF.Cos(angle));
    }
}

/// <summary>What each tribe learned about how the players kill. Only what a witness saw.</summary>
public sealed class HabitBook
{
    private const float HalvesAfter = 120f; // Hours of the game.
    private const float Enough = 2.5f;
    private const float Most = 12f;

    private readonly Dictionary<int, (float[] Seen, float At)> _tribes = new();

    public bool Changed { get; set; }

    public void Saw(int tribe, Habit habit, float hours)
    {
        if (tribe < 0 || habit == Habit.None)
            return;
        var seen = Now(tribe, hours);
        seen[(int)habit - 1] = Math.Min(Most, seen[(int)habit - 1] + 1f);
        _tribes[tribe] = (seen, hours);
        Changed = true;
    }

    /// <summary>What they expect: seen often enough, and more often than everything else together.</summary>
    public Habit Expects(int tribe, float hours)
    {
        if (!_tribes.ContainsKey(tribe))
            return Habit.None;
        var seen = Now(tribe, hours);
        var best = Array.IndexOf(seen, seen.Max());
        return seen[best] >= Enough && seen[best] >= 0.5f * seen.Sum() ? (Habit)(best + 1) : Habit.None;
    }

    private float[] Now(int tribe, float hours)
    {
        if (!_tribes.TryGetValue(tribe, out var known))
            return new float[3];
        var fade = MathF.Pow(2f, -Math.Max(0f, hours - known.At) / HalvesAfter);
        return known.Seen.Select(s => s * fade).ToArray();
    }

    public override string ToString() => string.Join('|', _tribes.OrderBy(t => t.Key).Select(t => FormattableString.Invariant($"{t.Key},{t.Value.At:0.#},{t.Value.Seen[0]:0.##},{t.Value.Seen[1]:0.##},{t.Value.Seen[2]:0.##}")));

    public static HabitBook Read(string text)
    {
        var book = new HabitBook();
        foreach (var parts in (text ?? "").Split('|').Select(t => t.Split(',')).Where(p => p.Length == 5))
        {
            var numbers = parts.Select(p => float.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && float.IsFinite(n) && n >= 0f ? n : -1f).ToArray();
            if (numbers.All(n => n >= 0f))
                book._tribes[(int)numbers[0]] = (numbers.Skip(2).Select(n => Math.Min(Most, n)).ToArray(), numbers[1]);
        }

        return book;
    }
}

/// <summary>Notices when somebody who wants to get closer does not.</summary>
public sealed class Headway
{
    public const float Patience = 4f;
    private const float Enough = 0.8f;
    public const float LeftAlone = 20f;

    private float _x, _z, _since = -1f, _notBefore;

    /// <param name="wants">He goes for somebody who is not in reach.</param>
    /// <returns>True once when he is stuck. After that he is left alone for a while.</returns>
    public bool IsStuck(float x, float z, bool wants, float now)
    {
        if (!wants || now < _notBefore)
        {
            _since = -1f;
            return false;
        }

        if (_since < 0f || Tactics.Distance(x, z, _x, _z) >= Enough)
        {
            (_x, _z, _since) = (x, z, now);
            return false;
        }

        if (now - _since < Patience)
            return false;
        (_since, _notBefore) = (-1f, now + LeftAlone);
        return true;
    }
}

public enum Scouting
{
    None,
    /// <summary>He walks around the base and looks at it.</summary>
    Looks,
    /// <summary>He goes home with what he knows.</summary>
    Leaves,
}

/// <summary>A tribe sends somebody to look at the base before it comes.</summary>
public static class ScoutRules
{
    public const float Every = 72f;
    /// <summary>What he saw is worth something for so long.</summary>
    public const float Remembers = 48f;
    public const float Ring = 40f;
    public const int Stops = 6;
    public const float StopsFor = 5f;
    public const float SeenAt = 22f;
    public const float HomeAt = 80f;
    public const float Longest = 240f; // Real seconds.
    public const float FirstHour = 8f, LastHour = 18f;

    /// <summary>Traps make them careful: they look more often.</summary>
    public static float Wait(Habit expects) => expects == Habit.Traps ? Every / 2f : Every;

    /// <summary>The stops on a ring around the base, beginning where he is.</summary>
    public static List<(float X, float Z)> Round(float baseX, float baseZ, float fromX, float fromZ, bool left)
    {
        var start = MathF.Atan2(fromX - baseX, fromZ - baseZ);
        return Enumerable.Range(0, Stops).Select(i => start + (left ? -1f : 1f) * i * 2f * MathF.PI / Stops).Select(a => (baseX + Ring * MathF.Sin(a), baseZ + Ring * MathF.Cos(a))).ToList();
    }

    /// <summary>How easy this piece is to get through, 0: it is no wall. Higher is weaker.</summary>
    /// <param name="health">0 to 1.</param>
    public static float Weakness(string kind, float health)
    {
        var made = kind switch
        {
            "DoorStructure" => 1f,
            "FenceStructure" or "DeckRailStructure" => 0.95f,
            "DefensiveWallGateStructure" => 0.8f,
            "WallStructure" or "AngledWallStructure" => 0.7f,
            "DefensiveWallStructure" => 0.5f,
            "RockWallStructure" => 0.25f,
            _ => 0f,
        };
        return made <= 0f ? 0f : made + 0.8f * (1f - Math.Clamp(health, 0f, 1f));
    }
}

/// <summary>Which tribe looked at the base, and what it knows.</summary>
public sealed class ScoutBook
{
    public float NextAt { get; set; }
    public int Tribe { get; private set; } = -1;
    public float X { get; private set; }
    public float Y { get; private set; }
    public float Z { get; private set; }
    public float Until { get; private set; }

    public void Learn(int tribe, float x, float y, float z, float hours) => (Tribe, X, Y, Z, Until) = (tribe, x, y, z, hours + ScoutRules.Remembers);

    public bool Knows(int tribe, float hours) => tribe >= 0 && tribe == Tribe && hours < Until;

    public void Forget() => Tribe = -1;

    public override string ToString() => FormattableString.Invariant($"{NextAt:0.#};{Tribe};{X:0.##};{Y:0.##};{Z:0.##};{Until:0.#}");

    public static ScoutBook Read(string text)
    {
        var numbers = (text ?? "").Split(';').Select(p => float.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && float.IsFinite(n) ? n : float.NaN).ToArray();
        return numbers.Length != 6 || numbers.Any(float.IsNaN) ? new ScoutBook() : new ScoutBook { NextAt = numbers[0], Tribe = (int)numbers[1], X = numbers[2], Y = numbers[3], Z = numbers[4], Until = numbers[5] };
    }
}
