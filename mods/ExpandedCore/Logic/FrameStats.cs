namespace ExpandedCore;

/// <summary>Frame times over a while, for comparing two states of a game.</summary>
public sealed class FrameStats
{
    private readonly List<float> _ms = new(20000);

    public int Count => _ms.Count;

    public void Add(float seconds) => _ms.Add(seconds * 1000f);

    public string Describe()
    {
        if (_ms.Count == 0)
            return "no frames";
        var sorted = _ms.OrderBy(v => v).ToList();
        float At(double part) => sorted[Math.Min(sorted.Count - 1, (int)(sorted.Count * part))];
        return FormattableString.Invariant($"average {sorted.Average():0.00} ms, median {At(0.5):0.00}, 95 % under {At(0.95):0.00}, 99 % under {At(0.99):0.00}, longest {sorted[^1]:0.00}, {sorted.Count} frames");
    }
}
