namespace ExpandedCore;

/// <summary>Notices when the game stops answering. Beat comes from the game, Look from a thread of its own.</summary>
public sealed class FreezeWatch
{
    private readonly TimeSpan _limit;
    private readonly Action<string> _write;
    private readonly object _lock = new();
    private DateTime _lastBeat;
    private string _doing = "";
    private bool _frozen;

    public FreezeWatch(TimeSpan limit, Action<string> write)
    {
        _limit = limit;
        _write = write;
    }

    /// <summary>What the game is about to do, for the log line.</summary>
    public string Doing
    {
        set { lock (_lock) _doing = value; }
    }

    public void Beat(DateTime now)
    {
        lock (_lock)
        {
            if (_frozen)
                _write($"freeze: over after {(now - _lastBeat).TotalSeconds:0} s");
            _frozen = false;
            _lastBeat = now;
        }
    }

    public void Look(DateTime now)
    {
        lock (_lock)
        {
            if (_frozen || _lastBeat == default || now - _lastBeat < _limit)
                return;
            _frozen = true;
            _write($"freeze: no answer for {(now - _lastBeat).TotalSeconds:0} s, while: {_doing}");
        }
    }
}
