using System.Globalization;

namespace ExpandedCore;

/// <summary>So many of one item, by the game's number.</summary>
public readonly record struct Loot(int Item, int Count);

/// <summary>What an event is worth: a full share for every player and one prize for the group. Never things that exist only once, never story things.</summary>
public static class EventLoot
{
    /// <summary>Rounds for a gun the player has.</summary>
    public const int Rounds = -2;

    private const int Pistol = 362, Buckshot = 364, Slugs = 363, Rifle = 387, Bolts = 368;
    private const int Pills = 437, HealthMix = 455, Batteries = 527, Wire = 418, Circuit = 416, Tape = 419, Rope = 403, Cloth = 415, Grenade = 381, BoneArmour = 494;
    private const int TechArmour = 554, Resin = 390, TechMesh = 553, Solafite = 664, TimeBomb = 417;

    /// <summary>The guns, and what they shoot. The first one a player has counts.</summary>
    private static readonly (int Gun, int Ammo)[] Guns = { (8395, Rifle), (361, Rifle), (355, Pistol), (386, Pistol), (358, Buckshot), (365, Bolts) };

    /// <summary>For each player, into the bag.</summary>
    public static IReadOnlyList<Loot> Share(Happening what) => what switch
    {
        Happening.Supplies => new Loot[] { new(Rounds, 40), new(Pills, 2), new(HealthMix, 2), new(Batteries, 4), new(Wire, 3), new(Circuit, 3), new(Tape, 2) },
        Happening.Wish => new Loot[] { new(Rope, 3), new(Cloth, 4), new(Tape, 2), new(Circuit, 2) },
        Happening.Siege => new Loot[] { new(Rounds, 30), new(Grenade, 2), new(Pills, 2), new(HealthMix, 2), new(BoneArmour, 3) },
        _ => Array.Empty<Loot>(),
    };

    /// <summary>For the group, on the ground.</summary>
    public static IReadOnlyList<Loot> Prize(Happening what) => what switch
    {
        Happening.Supplies => new Loot[] { new(TechArmour, 1), new(Resin, 1), new(TechMesh, 1) },
        Happening.Wish => new Loot[] { new(Solafite, 2), new(Resin, 1) },
        Happening.Siege => new Loot[] { new(TechArmour, 1), new(TimeBomb, 2) },
        _ => Array.Empty<Loot>(),
    };

    /// <summary>Without a gun: the most common rounds.</summary>
    public static int AmmoFor(Func<int, bool> has) => Guns.Where(g => has(g.Gun)).Select(g => g.Ammo).Append(Pistol).First();

    private static bool IsAmmo(int item) => item is Pistol or Buckshot or Slugs or Rifle or Bolts;

    /// <summary>What a guest says did not fit into the bag. More than the share holds is never dropped.</summary>
    public static List<Loot> Rest(Happening what, IEnumerable<Loot> said)
    {
        var left = Share(what).ToDictionary(l => l.Item, l => l.Count);
        var rest = new List<Loot>();
        foreach (var (item, count) in said)
        {
            var key = IsAmmo(item) ? Rounds : item;
            var fits = Math.Min(count, left.GetValueOrDefault(key));
            if (fits <= 0)
                continue;
            left[key] -= fits;
            rest.Add(new Loot(item, fits));
        }

        return rest;
    }

    /// <summary>How many things lie on the ground for it: rounds lie there in boxes.</summary>
    public static int Pieces(Loot loot) => IsAmmo(loot.Item) ? (loot.Count + 9) / 10 : loot.Count;

    public static string Pack(IEnumerable<Loot> things) => string.Join(',', things.Select(t => string.Create(CultureInfo.InvariantCulture, $"{t.Item}:{t.Count}")));

    /// <summary>Whatever is no proper thing is left out: it may come from another PC.</summary>
    public static List<Loot> Read(string text)
    {
        var things = new List<Loot>();
        foreach (var part in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Take(12))
        {
            var cells = part.Split(':');
            if (cells.Length == 2 && int.TryParse(cells[0], NumberStyles.None, CultureInfo.InvariantCulture, out var item) && int.TryParse(cells[1], NumberStyles.None, CultureInfo.InvariantCulture, out var count)
                && item > 0 && count is > 0 and <= 100 && things.All(t => t.Item != item))
                things.Add(new Loot(item, count));
        }

        return things;
    }

    /// <summary>"3 Cloth, 2 Rope".</summary>
    public static string Words(IEnumerable<Loot> things, Func<int, string> nameOf) => string.Join(", ", things.Select(t => $"{t.Count} {nameOf(t.Item)}"));

    /// <summary>Somebody brings things.</summary>
    /// <param name="over">What nobody asked for, or too many: it goes back.</param>
    /// <returns>What is still missing.</returns>
    public static List<Loot> Bring(IReadOnlyList<Loot> needs, IReadOnlyList<Loot> brought, out List<Loot> over)
    {
        var missing = needs.ToDictionary(n => n.Item, n => n.Count);
        over = new List<Loot>();
        foreach (var (item, count) in brought)
        {
            var taken = Math.Min(count, missing.GetValueOrDefault(item));
            if (taken > 0)
                missing[item] -= taken;
            if (count > taken)
                over.Add(new Loot(item, count - taken));
        }

        return missing.Where(m => m.Value > 0).Select(m => new Loot(m.Key, m.Value)).ToList();
    }
}
