namespace ExpandedCore;

/// <summary>When the Knight V in the hand may go into the inventory, and where it finds room there.</summary>
public static class KnightBagRules
{
    public const int Most = 1;

    /// <summary>The key press that picked it up must not store it at once.</summary>
    public const float HeldFor = 0.6f;

    /// <summary>The key also takes and opens things: the offer has to stand for a moment before a press counts.</summary>
    public const float OfferedFor = 0.2f;

    public enum Answer
    {
        Hidden,
        Full,
        Offer,
    }

    public readonly record struct Hands(bool On, bool Shown, bool Holding, float HeldSeconds, bool Riding, bool Busy, bool OtherPrompt, int Stored);

    public static Answer Ask(Hands hands)
    {
        // Without a place where it can be clicked nobody would get it out again.
        if (!hands.On || !hands.Shown || !hands.Holding || hands.HeldSeconds < HeldFor || hands.Riding || hands.Busy || hands.OtherPrompt)
            return Answer.Hidden;
        return hands.Stored >= Most ? Answer.Full : Answer.Offer;
    }

    /// <summary>It lies in the inventory but may not, or cannot be seen there: the player gets it into the hands.</summary>
    public static bool GiveBack(bool on, bool shown, int stored) => stored > 0 && (!on || !shown);

    public enum Sight
    {
        Wait,
        Seen,
        Missing,
    }

    /// <summary>The game puts the thing there at once, but may load its model only then.</summary>
    public static Sight Look(bool seen, bool there, float seconds) =>
        seen ? Sight.Seen : seconds < (there ? 3f : 0.5f) ? Sight.Wait : Sight.Missing;

    /// <summary>The place with the most room between the other things, near the middle if there are several.</summary>
    public static (float X, float Z, float Room) FreeSpot(IReadOnlyList<(float X, float Z)> things)
    {
        const float step = 0.04f;
        const float enough = 0.3f;
        const float edges = 0.05f; // Single things far outside do not count as part of the layout.
        if (things.Count == 0)
            return (0f, 0f, enough);
        var xs = things.Select(t => t.X).OrderBy(x => x).ToList();
        var zs = things.Select(t => t.Z).OrderBy(z => z).ToList();
        var skip = (int)(things.Count * edges);
        var (left, right, near, far) = (xs[skip], xs[xs.Count - 1 - skip], zs[skip], zs[zs.Count - 1 - skip]);
        var (middleX, middleZ) = ((left + right) / 2f, (near + far) / 2f);
        var best = (X: middleX, Z: middleZ, Room: -1f);
        var bestAway = float.MaxValue;
        for (var x = left; x <= right + step / 2f; x += step)
        for (var z = near; z <= far + step / 2f; z += step)
        {
            var room = MathF.Min(enough, things.Min(t => Distance(t.X - x, t.Z - z)));
            var away = Distance(x - middleX, z - middleZ);
            if (room < best.Room - 0.001f || (room < best.Room + 0.001f && away >= bestAway))
                continue;
            (best, bestAway) = ((x, z, room), away);
        }

        return best;
    }

    /// <summary>How much smaller it is shown to fit between the others.</summary>
    public static float Scale(float width, float room) => width <= 0f ? 1f : Math.Clamp(room * 1.8f / width, 0.45f, 1f);

    private static float Distance(float x, float z) => MathF.Sqrt(x * x + z * z);
}
