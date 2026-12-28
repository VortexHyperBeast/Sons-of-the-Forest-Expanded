namespace ExpandedCore;

/// <summary>
/// Notices that the game never finished taking something in hand. Until it does the player counts as busy and can take or use nothing.
/// Long actions of the game (riding, sitting, cutscenes) keep the player busy too: they never leave an item waiting for its slot, and do not begin by getting into or out of the water.
/// </summary>
internal sealed class HandsWatch
{
    public const float WaitingTooLong = 12f;
    public const float WaterTooLong = 30f;
    public const float Remarkable = 20f;
    private const float WaterCounts = 2f;

    private float _busySince = -1f;
    private float _waitingSince = -1f;
    private int _waiting;
    private bool _swam;
    private float _changedWater = float.NegativeInfinity;
    private bool _told;

    public enum Verdict
    {
        Fine,

        /// <summary>Said once: busy for long, but it may be meant to be.</summary>
        Remarkable,
        Stuck,
    }

    /// <param name="busy">The game says the player is in the middle of something, in the plain view of the world.</param>
    /// <param name="waiting">The item that waits for its slot, 0 for none.</param>
    /// <param name="held">The player cannot move: sits, rides or is held by a scene.</param>
    public Verdict Step(float now, bool busy, int waiting, bool swimming, bool held)
    {
        if (swimming != _swam)
            (_swam, _changedWater) = (swimming, now);
        if (!busy)
        {
            Forget();
            return Verdict.Fine;
        }

        if (_busySince < 0f)
            _busySince = now;
        if (waiting != _waiting || waiting == 0)
            (_waiting, _waitingSince) = (waiting, now);
        var fromWater = Math.Abs(_changedWater - _busySince) < WaterCounts;
        if (waiting != 0 && now - _waitingSince >= WaitingTooLong || fromWater && !held && now - _busySince >= WaterTooLong)
        {
            Forget();
            return Verdict.Stuck;
        }

        if (_told || now - _busySince < Remarkable)
            return Verdict.Fine;
        _told = true;
        return Verdict.Remarkable;
    }

    public void Reset()
    {
        Forget();
        _swam = false;
        _changedWater = float.NegativeInfinity;
    }

    private void Forget()
    {
        _busySince = _waitingSince = -1f;
        _waiting = 0;
        _told = false;
    }
}
