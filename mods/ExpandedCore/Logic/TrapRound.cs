namespace ExpandedCore;

/// <summary>What the host sees when it looks at a trap.</summary>
public enum TrapSight
{
    /// <summary>Taken down, or it burnt.</summary>
    Gone,

    /// <summary>Set, by whomever.</summary>
    Set,

    /// <summary>A caught animal is in it: a reset would let it go.</summary>
    HoldsCatch,

    /// <summary>Somebody or something is where it would go off again.</summary>
    InTheWay,

    /// <summary>It is still turning.</summary>
    Running,

    /// <summary>Went off, and nothing speaks against a reset.</summary>
    Ready,
}

/// <summary>
/// The traps that were found sprung when the players woke up, one after the other. Each is reset at most once. One that somebody else
/// has set in the meantime is dropped for good, so that whatever happens to it later is not undone.
/// </summary>
public sealed class TrapRound
{
    public const int UsualDistance = 100;
    public const int LeastDistance = 20;
    public const int MostDistance = 500;

    /// <summary>A sleep that is broken off at once is no night.</summary>
    public const double LeastSleep = 1;

    private const float StepEvery = 0.1f; // Every reset goes to the guests and makes a sound.
    private const float AgainAfter = 0.5f;
    private const float GiveUpAfter = 120f;

    private readonly Queue<(int Key, float At)> _waiting = new();
    private readonly HashSet<int> _dropped = new();
    private float _until;
    private float _nextStep;

    public int Count => _waiting.Count;

    public static bool Slept(double fromHours, double toHours) => toHours - fromHours >= LeastSleep;

    /// <summary>A new night: whatever was left over from the last one is found again anyway.</summary>
    public void Begin(IEnumerable<int> sprung, float now)
    {
        Clear();
        foreach (var key in sprung.Distinct())
            _waiting.Enqueue((key, now));
        _until = now + GiveUpAfter;
        _nextStep = now;
    }

    public void Clear()
    {
        _waiting.Clear();
        _dropped.Clear();
    }

    /// <summary>Somebody else reset it. Even when it has gone off again since then, it stays as it is.</summary>
    public void Drop(int key)
    {
        if (_waiting.Count > 0)
            _dropped.Add(key);
    }

    /// <summary>The trap to look at now, if it is time for one. Every one of them has to be answered with <see cref="Seen"/>.</summary>
    public bool Next(float now, out int key)
    {
        key = 0;
        if (_waiting.Count == 0 || now < _nextStep || now < _waiting.Peek().At)
            return false;
        key = _waiting.Dequeue().Key;
        return !_dropped.Contains(key);
    }

    /// <returns>True: reset it now.</returns>
    public bool Seen(int key, TrapSight sight, float now)
    {
        switch (sight)
        {
            case TrapSight.Ready:
                _nextStep = now + StepEvery;
                return true;
            case TrapSight.InTheWay or TrapSight.Running when now < _until:
                _waiting.Enqueue((key, now + AgainAfter));
                return false;
            default:
                return false;
        }
    }
}
