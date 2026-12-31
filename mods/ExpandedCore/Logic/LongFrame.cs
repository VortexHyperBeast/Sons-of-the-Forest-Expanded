using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;

namespace ExpandedCore;

/// <summary>Where the time of one long frame went.</summary>
/// <param name="Total">All of it, in ms.</param>
/// <param name="Compiling">First use of a method: ours to avoid.</param>
/// <param name="ModCleanup">.NET clears memory, for all mods together.</param>
/// <param name="Waiting">The thread did not run: it waited for the disk, or Windows gave the processor to something else.</param>
/// <param name="Loaded">Parts of the game read from the disk meanwhile: ours to avoid.</param>
/// <param name="GameCleanup">The game cleared its memory meanwhile. How long that took cannot be measured.</param>
public readonly record struct LongFrame(double Total, double Compiling, double ModCleanup, double Waiting, bool GameCleanup, string Loaded = "")
{
    /// <summary>What the feature itself took. With a clean-up of the game in it there is no telling, so nothing is held against the feature.</summary>
    // The clean-up runs on this thread or this thread waits for it, so both can be the same time.
    // Compiling can wait for the disk, so it can be longer than the time the thread ran.
    public double Own => GameCleanup ? 0 : Loaded != "" ? Total - ModCleanup : Math.Max(Math.Min(Compiling, Total - ModCleanup), Total - Math.Max(ModCleanup, Waiting));

    /// <summary>With what the patches took before the feature's own turn.</summary>
    public LongFrame With(HookMeter.Parts hooks) => this with
    {
        Waiting = Math.Min(Total, Waiting + hooks.Waiting), Compiling = Compiling + hooks.Compiling, ModCleanup = Math.Min(Total, ModCleanup + hooks.Cleanup),
    };

    public override string ToString()
    {
        var parts = new List<string> { FormattableString.Invariant($"own {Own:0.0}") };
        if (Compiling >= 0.05)
            parts.Add(FormattableString.Invariant($"of it compiling {Compiling:0.0}"));
        if (ModCleanup > 0)
            parts.Add(FormattableString.Invariant($"mods' memory clean-up {ModCleanup:0.0}"));
        if (Waiting >= 0.5)
            parts.Add(FormattableString.Invariant($"waiting {Waiting:0.0}"));
        if (Loaded != "")
            parts.Add($"loading {Loaded}");
        if (GameCleanup)
            parts.Add("game's memory clean-up in it");
        return FormattableString.Invariant($"{Total:0.0} ms: ") + string.Join(", ", parts);
    }
}

/// <summary>Taken before some work; says afterwards where the time went. Cheap enough for every frame.</summary>
public readonly struct LongFrameProbe
{
    private static double _cyclesPerMs;

    private readonly TimeSpan _compiling;
    private readonly int _cleanups;
    private readonly int _loaded;
    private readonly ulong _cycles;
    private readonly int _gameCleanups;

    /// <param name="gameCleanups">How often the game cleared its memory so far.</param>
    public LongFrameProbe(int gameCleanups)
    {
        _gameCleanups = gameCleanups;
        _compiling = JitInfo.GetCompilationTime(currentThread: true);
        _cleanups = GC.CollectionCount(0);
        _loaded = LoadedCode.Count;
        _cycles = Cycles();
    }

    /// <param name="earlierMs">The part of the time that was before the probe.</param>
    public LongFrame Explain(double totalMs, int gameCleanups, double earlierMs = 0)
    {
        var cycles = Cycles() - _cycles;
        var pause = GC.CollectionCount(0) != _cleanups ? LastCleanup() : 0;
        var waiting = _cyclesPerMs > 0 ? Math.Max(0, totalMs - earlierMs - cycles / _cyclesPerMs) : 0;
        return new LongFrame(totalMs, (JitInfo.GetCompilationTime(currentThread: true) - _compiling).TotalMilliseconds,
            Math.Min(pause, totalMs), waiting, gameCleanups != _gameCleanups, LoadedCode.Since(_loaded));
    }

    /// <summary>How fast the processor counts. Takes about 10 ms, call it once at the start.</summary>
    public static void Calibrate()
    {
        for (var i = 0; i < 5; i++)
        {
            var clock = Stopwatch.StartNew();
            var start = Cycles();
            while (clock.Elapsed.TotalMilliseconds < 2)
            {
            }

            // The best of the tries: in the others something else ran in between.
            _cyclesPerMs = Math.Max(_cyclesPerMs, (Cycles() - start) / clock.Elapsed.TotalMilliseconds);
        }
    }

    /// <summary>ms the last memory clean-up of the mods took.</summary>
    public static double LastCleanup()
    {
        var pause = 0.0;
        foreach (var part in GC.GetGCMemoryInfo(GCKind.Any).PauseDurations)
            pause += part.TotalMilliseconds;
        return pause;
    }

    /// <summary>For work inside the game's own: a mark before it...</summary>
    public static ulong Mark() => Cycles();

    /// <summary>...and how many of the ms since then the thread did not run.</summary>
    public static double WaitedSince(ulong mark, double ms) => _cyclesPerMs > 0 ? Math.Max(0, ms - (Cycles() - mark) / _cyclesPerMs) : 0;

    private static ulong Cycles() => OperatingSystem.IsWindows() && QueryThreadCycleTime(GetCurrentThread(), out var cycles) ? cycles : 0;

    /// <summary>The number Windows gives this thread, 0 elsewhere.</summary>
    public static long ThreadNumber() => OperatingSystem.IsWindows() ? GetCurrentThreadId() : 0;

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll")]
    private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
}
