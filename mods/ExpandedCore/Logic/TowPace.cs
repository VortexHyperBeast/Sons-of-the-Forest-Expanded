namespace ExpandedCore;

/// <summary>How often pulled carts must be put behind what pulls them: every frame only while it moves and somebody could see it.</summary>
public sealed class TowPace
{
    /// <summary>A cart still turns onto its ground for a moment after everything stands.</summary>
    public const double Settles = 1.0;
    public const double Every = 0.1;

    private double _movedAt = double.NegativeInfinity;
    private double _next;

    public bool Resting { get; private set; } = true;

    /// <summary>Asked in every frame, before anything of the game is read.</summary>
    public bool Due(double now) => now >= _next;

    /// <summary>Whether they are put in their places now.</summary>
    /// <param name="moved">What pulls is somewhere else than before.</param>
    public bool Pull(bool moved, bool near, double now)
    {
        if (moved)
            _movedAt = now;
        Resting = now - _movedAt > Settles;
        _next = Resting || !near ? now + Every : now;
        return !Resting;
    }

    /// <summary>Another cart was hitched or let go.</summary>
    public void Wake(double now) => (_movedAt, _next, Resting) = (now, 0, false);

    public void Reset() => (_movedAt, _next, Resting) = (double.NegativeInfinity, 0, true);
}
