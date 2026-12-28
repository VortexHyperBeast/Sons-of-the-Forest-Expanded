namespace ExpandedCore;

internal enum DiveStep
{
    None,
    Dress,
    Undress,
}

/// <summary>When the diving gear goes on and off. Short hops at the shore change nothing.</summary>
internal sealed class DiveTimer
{
    public const float PutOnAfter = 0.5f;
    public const float TakeOffAfter = 3f;
    private float _since = -1f;

    public bool Dressed { get; private set; }

    /// <param name="down">On the ground or dead: the own clothes come back at once.</param>
    public DiveStep Step(float now, bool swimming, bool down)
    {
        if (down)
        {
            _since = -1f;
            return TakeOff();
        }

        if (swimming == Dressed)
        {
            _since = -1f;
            return DiveStep.None;
        }

        if (_since < 0f)
            _since = now;
        if (now - _since < (swimming ? PutOnAfter : TakeOffAfter))
            return DiveStep.None;
        _since = -1f;
        Dressed = swimming;
        return swimming ? DiveStep.Dress : DiveStep.Undress;
    }

    /// <summary>At once, for a save.</summary>
    public DiveStep TakeOff()
    {
        _since = -1f;
        if (!Dressed)
            return DiveStep.None;
        Dressed = false;
        return DiveStep.Undress;
    }

    public void Reset()
    {
        _since = -1f;
        Dressed = false;
    }
}

/// <summary>Which clothes come off and go on again. What the player changed by hand stays.</summary>
internal static class Outfit
{
    /// <param name="before">Worn before the wet suit went on.</param>
    /// <param name="after">Worn right after it.</param>
    /// <param name="now">Worn now.</param>
    /// <param name="slot">The place on the body of a piece.</param>
    /// <returns>Null when the player took the wet suit off: then nothing is changed.</returns>
    public static (List<int> Remove, List<int> Wear)? Restore(IReadOnlyCollection<int> before, IReadOnlyCollection<int> after,
        IReadOnlyCollection<int> now, int suit, Func<int, int> slot)
    {
        if (!now.Contains(suit))
            return null;
        // Put on by the player while swimming.
        var own = now.Where(id => id != suit && !after.Contains(id)).ToList();
        var taken = own.Select(slot).ToHashSet();
        var remove = now.Where(id => !before.Contains(id) && !own.Contains(id)).ToList();
        // Only what the suit pushed off: what the player took off himself was still there right after it.
        var wear = before.Where(id => !now.Contains(id) && !after.Contains(id) && !taken.Contains(slot(id))).ToList();
        return (remove, wear);
    }
}
