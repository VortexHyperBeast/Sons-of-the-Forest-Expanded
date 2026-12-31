using System.Diagnostics;
using System.Runtime;

namespace ExpandedCore;

/// <summary>
/// Time a feature's patches take inside the game's own work, summed up until the feature's next turn. For the rare long ones it
/// also knows how much of it was compiling, memory clean-up or standing still, which afterwards nobody could tell any more.
/// </summary>
public sealed class HookMeter
{
    /// <summary>Taken before the work, handed back after it.</summary>
    public readonly record struct Mark(long Ticks, ulong Cycles, TimeSpan Compiling, int Cleanups);

    /// <summary>In ms.</summary>
    public readonly record struct Parts(double Waiting, double Compiling, double Cleanup);

    private static readonly long LongTicks = Stopwatch.Frequency / 2000;

    private long _ticks;
    private Parts _parts;

    /// <summary>What was in the time given by <see cref="Take"/> last.</summary>
    public Parts Last { get; private set; }

    public static Mark Begin() => new(Stopwatch.GetTimestamp(), LongFrameProbe.Mark(), JitInfo.GetCompilationTime(currentThread: true), GC.CollectionCount(0));

    /// <returns>How many ms it took.</returns>
    public double End(Mark mark)
    {
        var took = Stopwatch.GetTimestamp() - mark.Ticks;
        _ticks += took;
        var ms = took * 1000.0 / Stopwatch.Frequency;
        if (took < LongTicks)
            return ms;
        _parts = new Parts(
            _parts.Waiting + LongFrameProbe.WaitedSince(mark.Cycles, ms),
            _parts.Compiling + (JitInfo.GetCompilationTime(currentThread: true) - mark.Compiling).TotalMilliseconds,
            _parts.Cleanup + (GC.CollectionCount(0) != mark.Cleanups ? Math.Min(ms, LongFrameProbe.LastCleanup()) : 0));
        return ms;
    }

    /// <summary>In ticks of the stopwatch. Begins anew.</summary>
    public long Take()
    {
        var took = _ticks;
        if (took > 0)
            (_ticks, Last, _parts) = (0, _parts, default);
        return took;
    }
}
