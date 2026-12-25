using System.Diagnostics;

namespace ExpandedCore;

/// <summary>How much time one feature takes per frame.</summary>
public sealed class CostMeter
{
    private static readonly double MsPerTick = 1000.0 / Stopwatch.Frequency;
    private long _start;
    private long _ticks;
    private long _worst;
    private long _last;
    private long _worstBefore;
    private long _worstCleanup;

    public int Frames { get; private set; }

    /// <summary>Frames in which memory was cleaned up. They are not in the other numbers.</summary>
    public int Cleanups { get; private set; }
    public double WorstCleanup => _worstCleanup * MsPerTick;
    public double Average => Frames == 0 ? 0 : _ticks * MsPerTick / Frames;
    public double Worst => _worst * MsPerTick;
    public double Last => _last * MsPerTick;
    public bool LastWasWorst { get; private set; }

    public void Begin() => _start = Stopwatch.GetTimestamp();

    public void End() => Add(Stopwatch.GetTimestamp() - _start);

    public void Add(long ticks)
    {
        Frames++;
        _ticks += ticks;
        _last = ticks;
        _worstBefore = _worst;
        LastWasWorst = ticks > _worst;
        _worst = Math.Max(_worst, ticks);
    }

    /// <summary>The last frame was long for a reason that is not the feature's.</summary>
    public void TakeOut()
    {
        Frames--;
        _ticks -= _last;
        _worst = _worstBefore;
        LastWasWorst = false;
        Cleanups++;
        _worstCleanup = Math.Max(_worstCleanup, _last);
    }

    public void Reset() => (Frames, Cleanups, _ticks, _worst, _worstBefore, _worstCleanup, _last) = (0, 0, 0, 0, 0, 0, 0);
}
