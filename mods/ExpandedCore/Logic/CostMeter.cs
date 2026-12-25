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

    public void End() => Add(Stopwatch.GetTimestamp() - _start);

    public void Add(long ticks)
    {
        Frames++;
        _ticks += ticks;
        _worst = Math.Max(_worst, ticks);
    }

    public void Reset() => (Frames, _ticks, _worst) = (0, 0, 0);
}
