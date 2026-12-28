using System.Diagnostics;
using System.Text;

namespace ExpandedCore;

internal interface IFeature
{
    string Name { get; }

    /// <summary>What it did last, to know where a long frame came from.</summary>
    string Doing => "";

    /// <summary>Time its patches took inside the game's own work since the last call, in ticks of the stopwatch.</summary>
    long TakeHooked() => 0;

    /// <summary>Of the time that <see cref="TakeHooked"/> gave last: ms in which the thread did not run. Asked after a long frame only.</summary>
    double HookWaited => 0;

    /// <summary>Of the last <see cref="Update"/>: ms of work that is the game's own and would take as long without the mod, such as writing the world.
    /// It is shown apart and does not count as the feature's.</summary>
    double GameMs => 0;

    /// <summary>Not a part of the mod: its time is shown, but does not count.</summary>
    bool ForTests => false;

    /// <summary>Called every frame until it says true, then <see cref="Update"/> begins. For everything whose first use is slow.</summary>
    bool Prepare() => true;

    /// <summary>Seconds it can do without <see cref="Update"/>, asked anew in every frame, so only our own values may be read in it.
    /// Most of the time of a feature with nothing to do is being called at all: rest then, but never while something moves or a button counts.</summary>
    float Rest => 0f;

    /// <summary>Every frame, or less often with <see cref="Rest"/>. An error is written to the log; five in a minute switch the feature off until the main menu.</summary>
    void Update(float now);

    /// <summary>Back in the main menu.</summary>
    void Reset();
}

/// <summary>Runs the features, so that one that fails or is slow is seen and does not take the others down.</summary>
internal sealed class Features
{
    private const double LongMs = 1.0;
    private const int MostLongFrames = 50;
    private static readonly long LongTicks = (long)(LongMs * Stopwatch.Frequency / 1000);

    private sealed class Entry
    {
        public IFeature Feature;
        public bool Vital;
        public readonly SafeMode Safe = new();
        public readonly CostMeter Cost = new();
        public string LastError;
        public int Errors;
        public bool Prepared;
        public string Worst = "";
        public Turns Turns;
        public int GameTimes;
        public double GameWorst;
    }

    private readonly List<Entry> _entries = new();
    private int _longFrames;

    /// <param name="vital">Never switched off, because the game would not be safe without it.</param>
    public void Add(IFeature feature, bool vital = false) => _entries.Add(new Entry { Feature = feature, Vital = vital, Turns = new Turns(_entries.Count) });

    /// <summary>All features and the measuring itself, without the patches.</summary>
    public CostMeter Whole { get; } = new();

    public void Update(float now)
    {
        Whole.Begin();
        UpdateAll(now);
        Whole.End();
    }

    private void UpdateAll(float now)
    {
        foreach (var entry in _entries)
        {
            if (entry.Safe.Off && !entry.Vital)
                continue;
            if (!entry.Prepared && !Prepare(entry, now))
                continue;
            var hooked = entry.Feature.TakeHooked();
            if (hooked < LongTicks && !entry.Turns.Due(now, entry.Feature.Rest))
            {
                // Its patches worked all the same, and the frame counts.
                entry.Cost.Add(hooked);
                entry.Cost.Own(entry.Cost.LastMs);
                continue;
            }

            var probe = new LongFrameProbe(Il2CppSystem.GC.CollectionCount(0));
            entry.Cost.Begin(hooked);
            try
            {
                entry.Feature.Update(now);
            }
            catch (Exception e)
            {
                Failed(entry, now, e);
            }

            var game = entry.Feature.GameMs;
            if (game > 0)
            {
                entry.GameTimes++;
                entry.GameWorst = Math.Max(entry.GameWorst, game);
            }

            var longest = entry.Cost.End(game);
            var ms = entry.Cost.LastMs;
            if (ms < LongMs)
            {
                entry.Cost.Own(ms);
                if (longest)
                    entry.Worst = entry.Feature.Doing;
                continue;
            }

            if (game > 0)
            {
                // What was waiting and what was work cannot be told apart from the game's part any more.
                entry.Cost.Own(ms);
                if (longest)
                    entry.Worst = entry.Feature.Doing;
                CoreLog.Info(FormattableString.Invariant($"{entry.Feature.Name}: {entry.Feature.Doing} {ms:0.0} ms, besides the game's own {game:0} ms"));
                continue;
            }

            var frame = probe.Explain(ms, Il2CppSystem.GC.CollectionCount(0), hooked * 1000.0 / Stopwatch.Frequency);
            if (hooked >= LongTicks)
                frame = frame with { Waiting = frame.Waiting + Math.Min(entry.Feature.HookWaited, ms) };
            entry.Cost.Own(frame.Own);
            var text = $"{(hooked >= LongTicks ? "inside the game's work" : entry.Feature.Doing)} {frame}".TrimStart();
            if (longest)
                entry.Worst = text;
            if (++_longFrames <= MostLongFrames)
                CoreLog.Info($"long frame, {entry.Feature.Name}: {text}");
        }
    }

    /// <summary>Measured apart: it happens once, right after the world has loaded.</summary>
    private static bool Prepare(Entry entry, float now)
    {
        var clock = Stopwatch.StartNew();
        try
        {
            entry.Prepared = entry.Feature.Prepare();
        }
        catch (Exception e)
        {
            // It can do without, only slower at first.
            entry.Prepared = true;
            Failed(entry, now, e);
        }

        if (entry.Prepared && clock.Elapsed.TotalMilliseconds >= LongMs)
            CoreLog.Info(FormattableString.Invariant($"{entry.Feature.Name}: getting ready took {clock.Elapsed.TotalMilliseconds:0.0} ms, once per world"));
        return entry.Prepared;
    }

    public void Reset()
    {
        foreach (var entry in _entries)
        {
            entry.Safe.Reset();
            entry.LastError = null;
            entry.Prepared = false;
            try
            {
                entry.Feature.Reset();
            }
            catch (Exception e)
            {
                CoreLog.Fail($"{entry.Feature.Name}, reset: {e}");
            }
        }
    }

    public void ResetCosts()
    {
        _longFrames = 0;
        Whole.Reset();
        foreach (var entry in _entries)
        {
            entry.Cost.Reset();
            entry.Worst = "";
            (entry.GameTimes, entry.GameWorst) = (0, 0);
        }
    }

    /// <summary>One line per feature: time per frame, errors.</summary>
    public string Describe()
    {
        var text = new StringBuilder();
        foreach (var e in _entries)
        {
            text.Append(FormattableString.Invariant($"{e.Feature.Name}: {e.Cost.Average:0.000} ms per frame, own {e.Cost.AverageOwn:0.000}, longest {e.Cost.Worst:0.00} ms{(e.Worst == "" ? "" : $" ({e.Worst})")}, longest of its own {e.Cost.WorstOwn:0.00} ms, {e.Cost.Frames} frames, {e.Errors} errors"));
            if (e.GameTimes > 0)
                text.Append(FormattableString.Invariant($", besides that {e.GameTimes} x the game's own work, longest {e.GameWorst:0} ms"));
            text.AppendLine(e.Safe.Off && !e.Vital ? ", SWITCHED OFF" : "");
        }

        text.Append(FormattableString.Invariant($"all together with the measuring, without patches: {Whole.Average:0.000} ms per frame"));
        return text.ToString();
    }

    private IEnumerable<Entry> Counted => _entries.Where(e => !e.Feature.ForTests);
    public double AverageMs => Counted.Sum(e => e.Cost.Average);
    public double AverageOwnMs => Counted.Sum(e => e.Cost.AverageOwn);
    public double WorstMs => Counted.Max(e => e.Cost.Worst);
    public double WorstOwnMs => Counted.Max(e => e.Cost.WorstOwn);

    private static void Failed(Entry entry, float now, Exception e)
    {
        entry.Errors++;
        // The same error every frame would fill the disk.
        if (entry.LastError != e.Message)
            CoreLog.Fail($"{entry.Feature.Name}: {e}");
        entry.LastError = e.Message;
        if (!entry.Safe.Error(now) || entry.Vital)
            return;
        CoreLog.Fail($"{entry.Feature.Name}: too many errors, switched off until the main menu");
        SonsSdk.SonsTools.ShowMessage($"Expanded: \"{entry.Feature.Name}\" had errors and is off now. Please send a bug report.", 10f);
    }
}
