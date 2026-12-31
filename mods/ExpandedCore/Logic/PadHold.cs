namespace ExpandedCore;

/// <summary>
/// One button of a gamepad held on its own, once per press. Asked every frame or a few times a second. A press that could not count at any moment
/// (the other bumper too, a window, a log to turn, another feature it belongs to) is spoiled until the button is let go: one press never does two things.
/// </summary>
public sealed class PadHold
{
    public const float Usual = 0.4f;

    private float _since = -1f;
    private bool _over;

    public bool Look(bool held, bool counts, float now, float after = Usual)
    {
        if (!held)
        {
            (_since, _over) = (-1f, false);
            return false;
        }

        _over |= !counts;
        if (_over)
            return false;
        if (_since < 0f)
            _since = now;
        if (now - _since < after)
            return false;
        _over = true;
        return true;
    }
}
