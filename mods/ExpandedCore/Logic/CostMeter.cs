using System.Diagnostics;

namespace ExpandedCore;

/// <summary>How much time one feature takes per frame.</summary>
public sealed class CostMeter
{
    private static readonly double MsPerTick = 1000.0 / Stopwatch.Frequency;
    private long _start;
    private long _ticks;
    private long _worst;

    public int Frames { get; private set; }
    public double Average => Frames == 0 ? 0 : _ticks * MsPerTick / Frames;
    public double Worst => _worst * MsPerTick;

    public void Begin() => _start = Stopwatch.GetTimestamp();

    /// <summary>True if this was the longest so far.</summary>
    public bool End() => Add(Stopwatch.GetTimestamp() - _start);

    public bool Add(long ticks)
    {
        Frames++;
        _ticks += ticks;
        if (ticks <= _worst)
            return false;
        _worst = ticks;
        return true;
    }

    public void Reset() => (Frames, _ticks, _worst) = (0, 0, 0);
}
