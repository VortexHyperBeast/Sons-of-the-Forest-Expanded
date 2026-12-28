using System.Diagnostics;

namespace ExpandedCore;

/// <summary>How much time one feature takes per frame.</summary>
public sealed class CostMeter
{
    private static readonly double MsPerTick = 1000.0 / Stopwatch.Frequency;
    private long _start;
    private long _ticks;
    private long _worst;
    private double _own;

    public int Frames { get; private set; }
    /// <summary>The longest frame that was the feature's own work.</summary>
    public double WorstOwn { get; private set; }
    public double LastMs { get; private set; }
    public double Average => Frames == 0 ? 0 : _ticks * MsPerTick / Frames;

    /// <summary>Only its own work, without the time this thread stood still for somebody else. One such stall of 40 ms is 0.04 ms per frame in a test of 1000 frames.</summary>
    public double AverageOwn => Frames == 0 ? 0 : _own / Frames;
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

    /// <summary>Once per frame, after <see cref="End"/> or <see cref="Add"/>.</summary>
    public void Own(double ms) => (WorstOwn, _own) = (Math.Max(WorstOwn, ms), _own + ms);

    public void Reset() => (Frames, _ticks, _worst, WorstOwn, _own) = (0, 0, 0, 0, 0);
}
