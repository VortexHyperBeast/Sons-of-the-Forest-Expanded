using Sons.Ai.Vail;

namespace ExpandedCore;

/// <summary>For tests: what this mod last told a character to do. Costs nothing while no test tracks anybody.</summary>
internal static class Orders
{
    private static readonly Dictionary<IntPtr, string> Last = new();
    private static int _count;

    public static bool Followed { get; private set; }

    public static void Follow(bool on)
    {
        Followed = on;
        Last.Clear();
    }

    /// <summary>Call whenever a feature makes a character do something.</summary>
    public static void Told(VailActor actor, string feature, string what)
    {
        // The number makes the same order twice two orders.
        if (Followed && actor != null)
            Last[actor.Pointer] = $"{feature}: {what} #{++_count}";
    }

    public static string Of(IntPtr actor) => Last.GetValueOrDefault(actor, "-");
}

/// <summary>For tests: what the test console itself costs, so that nobody takes it for the cost of a feature.</summary>
internal sealed class TestCost : IFeature
{
    private long _took;

    public string Name => "tracking (test console only, not in the sum)";
    public bool ForTests => true;
    public void Took(long ticks) => _took += ticks;

    public long TakeHooked()
    {
        var took = _took;
        _took = 0;
        return took;
    }

    public void Update(float now)
    {
    }

    public void Reset() => Orders.Follow(false);
}
