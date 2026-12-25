using System.Text;

namespace ExpandedCore;

internal interface IFeature
{
    string Name { get; }

    /// <summary>What it did last, to know where a long frame came from.</summary>
    string Doing => "";

    /// <summary>Every frame. An error is written to the log; five in a minute switch the feature off until the main menu.</summary>
    void Update(float now);

    /// <summary>Back in the main menu.</summary>
    void Reset();
}

/// <summary>Runs the features, so that one that fails or is slow is seen and does not take the others down.</summary>
internal sealed class Features
{
    private sealed class Entry
    {
        public IFeature Feature;
        public bool Vital;
        public readonly SafeMode Safe = new();
        public readonly CostMeter Cost = new();
        public string LastError;
        public int Errors;
        public string WorstDoing = "";
    }

    /// <summary>Longer ones are looked at one by one.</summary>
    private const double LongMs = 0.5;

    private readonly List<Entry> _entries = new();

    /// <param name="vital">Never switched off, because the game would not be safe without it.</param>
    public void Add(IFeature feature, bool vital = false) => _entries.Add(new Entry { Feature = feature, Vital = vital });

    public void Update(float now)
    {
        foreach (var entry in _entries)
        {
            if (entry.Safe.Off && !entry.Vital)
                continue;
            var before = Collections();
            entry.Cost.Begin();
            try
            {
                entry.Feature.Update(now);
            }
            catch (Exception e)
            {
                Failed(entry, now, e);
            }

            entry.Cost.End();
            if (entry.Cost.Last < LongMs)
                continue;
            // A clean-up of memory stops everything for a moment, whoever happens to be running.
            if (Collections() != before)
                entry.Cost.TakeOut();
            else if (entry.Cost.LastWasWorst)
                entry.WorstDoing = entry.Feature.Doing;
        }
    }

    public void Reset()
    {
        foreach (var entry in _entries)
        {
            entry.Safe.Reset();
            entry.LastError = null;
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

    public void ResetCosts() => _entries.ForEach(e => e.Cost.Reset());

    /// <summary>One line per feature: time per frame, errors.</summary>
    public string Describe()
    {
        var text = new StringBuilder();
        foreach (var e in _entries)
        {
            text.Append(FormattableString.Invariant($"{e.Feature.Name}: {e.Cost.Average:0.000} ms per frame, longest {e.Cost.Worst:0.00} ms{(e.WorstDoing == "" ? "" : $" ({e.WorstDoing})")}, {e.Cost.Frames} frames, {e.Errors} errors{(e.Cost.Cleanups == 0 ? "" : $", {e.Cost.Cleanups} memory clean-ups not counted, longest {e.Cost.WorstCleanup:0.00} ms")}"));
            text.AppendLine(e.Safe.Off && !e.Vital ? ", SWITCHED OFF" : "");
        }

        return text.ToString().TrimEnd();
    }

    public double AverageMs => _entries.Sum(e => e.Cost.Average);
    public double WorstMs => _entries.Max(e => e.Cost.Worst);

    /// <summary>Clean-ups of memory so far, of the loader and of the game.</summary>
    private static int Collections() => GC.CollectionCount(0) + Il2CppSystem.GC.CollectionCount(0);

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
