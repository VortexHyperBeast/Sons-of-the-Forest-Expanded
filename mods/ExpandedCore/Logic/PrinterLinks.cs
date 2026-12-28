namespace ExpandedCore;

/// <summary>Which printers a laptop works with. Only what is wired straight to it counts, and two laptops on the same wires disturb each other.</summary>
public static class PrinterLinks
{
    /// <summary>Follows the wires from one device and stops at each device it meets.</summary>
    /// <param name="next">What a wire is connected to.</param>
    /// <param name="ends">True for the hook of any device or source of power: a wire does not go on behind it.</param>
    public static List<T> Reached<T>(T from, Func<T, IEnumerable<T>> next, Func<T, bool> ends)
    {
        var seen = new HashSet<T> { from };
        var open = new Queue<T>(seen);
        var met = new List<T>();
        while (open.Count > 0)
        {
            foreach (var other in next(open.Dequeue()))
            {
                if (!seen.Add(other))
                    continue;
                if (ends(other))
                    met.Add(other);
                else
                    open.Enqueue(other);
            }
        }

        return met;
    }

    /// <param name="reached">For each laptop with power: the printers and laptops with power that its wires lead to.</param>
    /// <returns>For each laptop its printers, or null when another laptop disturbs it.</returns>
    public static Dictionary<T, List<T>> Share<T>(IReadOnlyDictionary<T, List<T>> reached)
    {
        bool Disturbed(T laptop) => reached.Any(o => !o.Key.Equals(laptop) &&
            (o.Value.Contains(laptop) || reached[laptop].Contains(o.Key) || o.Value.Intersect(reached[laptop]).Any()));
        return reached.ToDictionary(r => r.Key, r => Disturbed(r.Key) ? null : r.Value);
    }

    /// <summary>Stays with the printer it has, but turns to a free one while nobody looks and this one is busy.</summary>
    public static T Pick<T>(IReadOnlyList<T> printers, T current, Func<T, bool> busy, bool mayTurn) where T : class
    {
        var stays = current != null && printers.Contains(current);
        if (stays && !(mayTurn && busy(current)))
            return current;
        return printers.FirstOrDefault(p => !busy(p)) ?? (stays ? current : printers.FirstOrDefault());
    }
}
