namespace ExpandedCore;

/// <summary>When a feature that rests has its next turn. They begin at different moments, so that not all of them wake up in the same frame.</summary>
public sealed class Turns
{
    private const int Groups = 4;
    private readonly float _early;
    private float _last = float.MinValue;
    private bool _started;

    /// <param name="number">Which feature it is, in their order.</param>
    public Turns(int number) => _early = number % Groups / (float)Groups;

    /// <param name="rest">Seconds between two turns, 0 for every frame. A shorter one counts at once.</param>
    public bool Due(float now, float rest)
    {
        if (rest > 0f && now >= _last && now - _last < rest)
            return false;
        // After the first turn the next one comes early, by a different part for each group.
        _last = _started || rest <= 0f ? now : now - rest * _early;
        _started |= rest > 0f;
        return true;
    }
}
