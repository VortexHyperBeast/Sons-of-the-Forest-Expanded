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
    /// <summary>The longest frame that was the feature's own work.</summary>
    public double WorstOwn { get; private set; }
    public double LastMs { get; private set; }
    public double Average => Frames == 0 ? 0 : _ticks * MsPerTick / Frames;
    public double Worst => _worst * MsPerTick;

    /// <param name="already">Time it took outside of its turn in this frame, inside the game's own work.</param>
    public void Begin(long already = 0) => _start = Stopwatch.GetTimestamp() - already;

    /// <summary>True if this was the longest so far.</summary>
    /// <param name="others">Ms in between that do not count.</param>
    public bool End(double others = 0) => Add(Math.Max(0, Stopwatch.GetTimestamp() - _start - (long)(others / MsPerTick)));

    public bool Add(long ticks)
    {
        Frames++;
        _ticks += ticks;
        LastMs = ticks * MsPerTick;
        if (ticks <= _worst)
            return false;
        _worst = ticks;
        return true;
    }

    public void Own(double ms) => WorstOwn = Math.Max(WorstOwn, ms);

    public void Reset() => (Frames, _ticks, _worst, WorstOwn) = (0, 0, 0, 0);
}
