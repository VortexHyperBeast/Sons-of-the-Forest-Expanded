using System.Globalization;

namespace ExpandedCore;

/// <summary>Work that Kelvin gets better at.</summary>
public enum Skill
{
    Trees,
    Carrying,
    Repairs,
    FirstAid,
}

/// <summary>How brave Kelvin is, how fast he learns and what he takes care of. Courage and liking go from 0 to 100.</summary>
public static class KelvinRules
{
    public const float FirstCourage = 30f;
    /// <summary>From here on he runs to a player instead of cowering.</summary>
    public const float RunsFrom = 30f;
    /// <summary>From here on he defends himself, and goes on helping with enemies close by.</summary>
    public const float FightsFrom = 60f;
    public const float FirstLiking = 50f;
    /// <summary>So used to friendly cannibals that he no longer runs from them.</summary>
    public const float UsedToThem = 40f;
    /// <summary>Trees this close to a wall may hold it up, or fall on it.</summary>
    public const float KeepsFromBase = 3f;
    /// <summary>Around a tree symbol on the map.</summary>
    public const float KeepsAroundMark = 25f;
    public const float KeepsFromEnemies = 20f;
    /// <summary>Seconds without anything to do before he looks after the base.</summary>
    public const float IdleFor = 180f;
    public const int MostLevel = 5;
    private const float SlowestHelp = 20f;
    private const float FastestHelp = 12f;

    /// <summary>The most fear he can have now, null: as in the game.</summary>
    public static float? FearCap(float courage) => courage >= FightsFrom ? 20f : courage >= RunsFrom ? 45f : null;

    /// <summary>He needs some anger to hit back.</summary>
    public static bool HitsBack(float courage, float enemy) => courage >= FightsFrom && enemy < 4f;

    public static bool RunsToPlayer(float courage, float enemy, float player) => courage is >= RunsFrom and < FightsFrom && enemy < 14f && player is > 7f and < 60f;

    public static int Level(Skill skill, int done)
    {
        ReadOnlySpan<int> steps = skill == Skill.FirstAid ? stackalloc[] { 1, 3, 6, 10, 15 } : stackalloc[] { 5, 15, 35, 70, 120 };
        var level = 0;
        while (level < steps.Length && done >= steps[level])
            level++;
        return level;
    }

    /// <summary>How likely one blow with the axe counts twice.</summary>
    public static float DoubleBlow(int level) => 0.12f * Math.Clamp(level, 0, MostLevel);

    /// <summary>What finished work gives back, so that he rests less.</summary>
    public static float EnergyBack(int level) => 4f * Math.Clamp(level, 0, MostLevel);

    public static float HelpSeconds(int level) => SlowestHelp - (SlowestHelp - FastestHelp) * Math.Clamp(level, 0, MostLevel) / MostLevel;

    /// <summary>Whom he helps or runs to: the nearest, but he goes a little further for somebody he likes.</summary>
    public static float Prefers(float distance, float liking) => distance - 0.3f * (liking - FirstLiking);
}

/// <summary>What Kelvin remembers. It is saved with the world.</summary>
public sealed class KelvinBook
{
    private readonly int[] _done = new int[Enum.GetValues<Skill>().Length];
    private readonly Dictionary<string, float> _likes = new();

    public float Courage { get; private set; } = KelvinRules.FirstCourage;
    /// <summary>How used he is to cannibals who are friends.</summary>
    public float Used { get; private set; }
    public bool Changed { get; set; }

    public int Done(Skill skill) => _done[(int)skill];
    public int Level(Skill skill) => KelvinRules.Level(skill, Done(skill));
    public float Likes(string player) => player != null && _likes.TryGetValue(player, out var liking) ? liking : KelvinRules.FirstLiking;
    public string Favourite => _likes.Count == 0 ? null : _likes.MaxBy(l => l.Value) is { Value: > KelvinRules.FirstLiking } best ? best.Key : null;

    /// <returns>True when he reached a new level.</returns>
    public bool Practise(Skill skill)
    {
        var before = Level(skill);
        _done[(int)skill]++;
        Changed = true;
        return Level(skill) > before;
    }

    public void Encourage(float by) => (Courage, Changed) = (Math.Clamp(Courage + by, 0f, 100f), true);

    public void GetUsed(float by)
    {
        if (Used < 100f)
            (Used, Changed) = (Math.Clamp(Used + by, 0f, 100f), true);
    }

    public void Like(string player, float by)
    {
        if (player == null)
            return;
        _likes[player] = Math.Clamp(Likes(player) + by, 0f, 100f);
        Changed = true;
    }

    public void SetDone(Skill skill, int done) => (_done[(int)skill], Changed) = (Math.Max(0, done), true);

    public override string ToString()
    {
        string Text(float value) => value.ToString("0.#", CultureInfo.InvariantCulture);
        return $"1|{Text(Courage)}|{Text(Used)}|{string.Join(',', _done)}|{string.Join(',', _likes.Select(l => $"{l.Key}:{Text(l.Value)}"))}";
    }

    public static KelvinBook Read(string text)
    {
        var book = new KelvinBook();
        var parts = (text ?? "").Split('|');
        if (parts.Length != 5 || parts[0] != "1" || !Number(parts[1], out var courage) || !Number(parts[2], out var used))
            return book;
        (book.Courage, book.Used) = (Math.Clamp(courage, 0f, 100f), Math.Clamp(used, 0f, 100f));
        var done = parts[3].Split(',');
        for (var i = 0; i < Math.Min(done.Length, book._done.Length); i++)
            book._done[i] = int.TryParse(done[i], NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : 0;
        foreach (var pair in parts[4].Split(',').Select(p => p.Split(':')).Where(p => p.Length == 2 && p[0] != ""))
        {
            if (Number(pair[1], out var liking))
                book._likes[pair[0]] = Math.Clamp(liking, 0f, 100f);
        }

        return book;
    }

    private static bool Number(string text, out float value) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
}

public enum Aid
{
    None,
    Walks,
    Drags,
    Helps,
}

public enum AidEnd
{
    GoesOn,
    Done,
    /// <summary>He had to stop. He tries again after a rest, and what he did already counts for a while.</summary>
    Broken,
}

/// <param name="Down">Somebody is still on the ground.</param>
/// <param name="Distance">Metres from Kelvin to them.</param>
/// <param name="Enemy">Metres from them to the nearest enemy.</param>
/// <param name="Hurt">Somebody hit Kelvin since the last look.</param>
/// <param name="Safe">There is a better place to walk to.</param>
/// <param name="Arrived">He reached it.</param>
public readonly record struct AidLook(bool Down, float Distance, float Enemy, bool Hurt, bool Safe, bool Arrived);

/// <summary>Kelvin helps a player up: he goes there, pulls them away from enemies and needs a long time. He never fights for it.</summary>
public sealed class SlowAid
{
    public const float Reach = 1.8f;
    public const float LosesReach = 3f;
    public const float PullsWithin = 25f;
    public const float LongestWalk = 45f;
    public const float LongestPull = 20f;
    public const float TooClose = 8f;
    public const float Rest = 6f;
    private const float ForgetsAfter = 60f;

    private float _in;
    private bool _pulled;

    public Aid Step { get; private set; }
    /// <summary>0 to 1.</summary>
    public float Progress { get; private set; }

    public void Begin()
    {
        (Step, _in, _pulled) = (Aid.Walks, 0f, false);
    }

    /// <summary>For somebody else, or for a new time on the ground.</summary>
    public void Forget() => (Step, Progress, _in, _pulled) = (Aid.None, 0f, 0f, false);

    /// <summary>While he does something else.</summary>
    public void Wait(float seconds) => Progress = Math.Max(0f, Progress - seconds / ForgetsAfter);

    public AidEnd Next(AidLook look, float seconds, float needs, float courage)
    {
        if (Step == Aid.None)
            return AidEnd.GoesOn;
        if (!look.Down)
        {
            Forget();
            return AidEnd.Broken;
        }

        var brave = courage >= KelvinRules.FightsFrom;
        if (look.Hurt && !brave || Step == Aid.Helps && look.Enemy < TooClose && !brave)
            return Break();
        _in += seconds;
        switch (Step)
        {
            case Aid.Walks:
                if (look.Distance <= Reach)
                    Go(look.Enemy < PullsWithin && look.Safe && !_pulled ? Aid.Drags : Aid.Helps);
                else if (_in > LongestWalk)
                    return Break();
                return AidEnd.GoesOn;
            case Aid.Drags:
                _pulled = true;
                if (look.Arrived || _in > LongestPull)
                    Go(Aid.Helps);
                else if (look.Distance > LosesReach * 2f)
                    Go(Aid.Walks);
                return AidEnd.GoesOn;
            default:
                if (look.Distance > LosesReach)
                {
                    Go(Aid.Walks);
                    return AidEnd.GoesOn;
                }

                Progress = Math.Min(1f, Progress + seconds / Math.Max(1f, needs));
                if (Progress < 1f)
                    return AidEnd.GoesOn;
                Forget();
                return AidEnd.Done;
        }
    }

    private void Go(Aid step) => (Step, _in) = (step, 0f);

    private AidEnd Break()
    {
        Step = Aid.None;
        return AidEnd.Broken;
    }
}

/// <summary>One order of the game, by the numbers the game itself uses.</summary>
public readonly record struct JobStep(int Type, int Sub, int Sub2)
{
    public override string ToString() => $"{Type}.{Sub}.{Sub2}";

    public static JobStep? Read(string text)
    {
        var parts = (text ?? "").Split('.');
        return parts.Length == 3 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var type) && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var sub) &&
               int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var sub2) && type < 100 && sub < 1000 && sub2 < 100
            ? new JobStep(type, sub, sub2)
            : null;
    }
}

/// <summary>Several orders one after the other. The host has the real one, the others a copy of its text.</summary>
public sealed class JobList
{
    public const int Most = 8;
    private readonly List<JobStep> _steps = new();

    public IReadOnlyList<JobStep> Steps => _steps;
    public bool Runs { get; private set; }
    public bool Repeats { get; set; }
    public int At { get; private set; }
    public JobStep? Now => Runs && At < _steps.Count ? _steps[At] : null;

    public bool Add(JobStep step)
    {
        if (_steps.Count >= Most)
            return false;
        _steps.Add(step);
        return true;
    }

    public bool Remove(int index)
    {
        if (index < 0 || index >= _steps.Count)
            return false;
        _steps.RemoveAt(index);
        // Taking away what he does now stops him, everything else goes on.
        if (index < At)
            At--;
        else if (index == At)
            Stop();
        return true;
    }

    public bool Start()
    {
        (At, Runs) = (0, _steps.Count > 0);
        return Runs;
    }

    public void Stop() => (Runs, At) = (false, 0);

    /// <returns>What comes now, null when he is done with everything.</returns>
    public JobStep? Next()
    {
        if (!Runs)
            return null;
        if (++At >= _steps.Count)
        {
            At = 0;
            Runs = Repeats && _steps.Count > 0;
        }

        return Now;
    }

    public void Clear()
    {
        _steps.Clear();
        Stop();
    }

    public override string ToString() => $"{(Runs ? 1 : 0)};{At};{(Repeats ? 1 : 0)};{string.Join(',', _steps)}";

    public static JobList Read(string text)
    {
        var list = new JobList();
        var parts = (text ?? "").Split(';');
        if (parts.Length != 4)
            return list;
        foreach (var step in parts[3].Split(',').Select(JobStep.Read).Where(s => s != null).Take(Most))
            list._steps.Add(step.Value);
        list.Repeats = parts[2] == "1";
        if (parts[0] == "1" && int.TryParse(parts[1], out var at) && at >= 0 && at < list._steps.Count)
            (list.Runs, list.At) = (true, at);
        return list;
    }
}
