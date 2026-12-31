using System.Globalization;

namespace ExpandedCore;

/// <summary>A number of one kind of thing.</summary>
public readonly record struct Things(int Item, int Count);

/// <summary>Crafting and building with what lies in storage near by: what is missing, and from which shelf it is taken.</summary>
public static class StorageRules
{
    public const float Reach = 20f;

    /// <summary>The host is asked from where the player was a moment ago.</summary>
    public const float ReachOnHost = Reach + 5f;
    public const int MostKinds = 12;
    public const int MostOfOne = 100;

    /// <summary>What a player offers to craft: one recipe with all that is not on the mat yet.</summary>
    public sealed record Offer(int Recipe, List<Things> ToMat, List<Things> FromStorage);

    /// <summary>
    /// The recipes that can be finished with things from storage. The bag comes first: whatever is in it is not taken from storage,
    /// and a recipe that needs nothing from storage is no offer.
    /// </summary>
    /// <param name="recipes">What each one needs.</param>
    /// <param name="may">Things that may be taken and laid on the mat by the mod.</param>
    public static List<Offer> Offers(IReadOnlyList<IReadOnlyList<Things>> recipes, Func<int, int> onMat, Func<int, int> inBag, Func<int, int> inStorage, Func<int, bool> may)
    {
        var offers = new List<Offer>();
        for (var i = 0; i < recipes.Count; i++)
        {
            var toMat = new List<Things>();
            var fromStorage = new List<Things>();
            var possible = true;
            foreach (var (item, count) in recipes[i].GroupBy(t => t.Item).Select(g => new Things(g.Key, g.Sum(t => t.Count))))
            {
                var missing = count - onMat(item);
                if (missing <= 0)
                    continue;
                var fetch = Math.Max(0, missing - inBag(item));
                if (!may(item) || fetch > inStorage(item) || fetch > MostOfOne)
                {
                    possible = false;
                    break;
                }

                toMat.Add(new Things(item, missing));
                if (fetch > 0)
                    fromStorage.Add(new Things(item, fetch));
            }

            if (possible && fromStorage.Count is > 0 and <= MostKinds)
                offers.Add(new Offer(i, toMat, fromStorage));
        }

        return offers;
    }

    /// <summary>Of things that lie in the bag and not on the shoulder, for free building: enough for a while, without emptying the shelf.</summary>
    public const int NextPieces = 10;

    /// <summary>How many of the next piece to fetch when the last one was built into a house: as many as the arms hold.</summary>
    public static int ForFreeBuilding(bool inArms, int inBag, int room, int inStorage) => ForBuilding(inArms ? MostOfOne : NextPieces, inBag, room, inStorage);

    /// <summary>
    /// Food for the free places of a fire without a pot. Whoever has some of it raw in the bag sees it there and lays it on by hand: the bag comes first.
    /// </summary>
    public static int ForGrill(int freePlaces, int rawInBag, int room, int inStorage) => ForBuilding(freePlaces, rawInBag, room, inStorage);

    /// <summary>
    /// The recipes that use everything that is in already. Another one would leave something over, and in a pot that is lost.
    /// </summary>
    public static bool UsesAll(IReadOnlyList<Things> recipe, IEnumerable<int> lying) => lying.All(item => recipe.Any(t => t.Item == item && t.Count > 0));

    /// <summary>How many to fetch for a blueprint.</summary>
    public static int ForBuilding(int remaining, int inBag, int room, int inStorage) =>
        inBag > 0 ? 0 : Math.Max(0, Math.Min(Math.Min(remaining, room), Math.Min(inStorage, MostOfOne)));

    /// <summary>From the nearest shelf first. Null when there is not enough of everything: then nothing is taken.</summary>
    /// <param name="stores">How many of a thing are in each, nearest first.</param>
    public static List<(int Store, Things Taken)> Plan(IReadOnlyList<Things> wants, IReadOnlyList<Func<int, int>> stores)
    {
        var plan = new List<(int, Things)>();
        foreach (var (item, count) in wants)
        {
            var left = count;
            for (var i = 0; i < stores.Count && left > 0; i++)
            {
                var some = Math.Min(left, stores[i](item));
                if (some <= 0)
                    continue;
                plan.Add((i, new Things(item, some)));
                left -= some;
            }

            if (left > 0)
                return null;
        }

        return plan;
    }
}

/// <summary>
/// What players ask the host for, and what it answers, as text: "take|7|392:3,403:1". "cook" is the same for a pot: there raw food counts too, which
/// is never quite the same as another piece because it goes bad.
/// </summary>
public static class StorageTalk
{
    public static string Take(int number, IEnumerable<Things> wants) => $"take|{number}|{Pack(wants)}";
    public static string Cook(int number, IEnumerable<Things> wants) => $"cook|{number}|{Pack(wants)}";
    public static string Given(int number, IEnumerable<Things> things) => $"given|{number}|{Pack(things)}";

    /// <summary>The player has them. What did not fit goes back.</summary>
    public static string Got(int number, IEnumerable<Things> left) => $"got|{number}|{Pack(left)}";

    private static string Pack(IEnumerable<Things> things) => string.Join(',', things.Select(t => FormattableString.Invariant($"{t.Item}:{t.Count}")));

    /// <summary>Null when it is no such text. Written by other players: nothing in it is trusted.</summary>
    public static (string What, int Number, List<Things> Things)? Read(string text)
    {
        if (text?.Split('|') is not [("take" or "cook" or "given" or "got") and var what, var number, var list] || !Number(number, out var n))
            return null;
        var things = new List<Things>();
        foreach (var part in list.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Split(':') is not [var item, var count] || !Number(item, out var i) || !Number(count, out var c) || c > StorageRules.MostOfOne ||
                things.Any(t => t.Item == i) || things.Count >= StorageRules.MostKinds)
                return null;
            things.Add(new Things(i, c));
        }

        return what is "take" or "cook" && things.Count == 0 ? null : (what, n, things);
    }

    private static bool Number(string text, out int number) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0;
}

/// <summary>
/// What the host has taken out for players who have not said yet that they have it. Whoever leaves before gets nothing twice: it goes back.
/// </summary>
public sealed class Lent<TStore>
{
    public sealed record Entry(string Who, int Number, List<(TStore Store, Things Taken)> From);

    private readonly List<Entry> _open = new();

    public int Count => _open.Count;

    /// <summary>False when this number was used by this player already.</summary>
    public bool Add(string who, int number, List<(TStore Store, Things Taken)> from)
    {
        if (Has(who, number))
            return false;
        _open.Add(new Entry(who, number, from));
        return true;
    }

    public bool Has(string who, int number) => _open.Any(e => e.Who == who && e.Number == number);

    /// <summary>The player has them. What comes back is never more than what was given.</summary>
    public List<(TStore Store, Things Back)> Close(string who, int number, IReadOnlyList<Things> left)
    {
        var back = new List<(TStore, Things)>();
        var entry = _open.FirstOrDefault(e => e.Who == who && e.Number == number);
        if (entry == null)
            return back;
        _open.Remove(entry);
        foreach (var (item, count) in left)
        {
            var some = count;
            foreach (var (store, taken) in entry.From.Where(f => f.Taken.Item == item))
            {
                var here = Math.Min(some, taken.Count);
                if (here > 0)
                    back.Add((store, new Things(item, here)));
                some -= here;
            }
        }

        return back;
    }

    /// <summary>Everything of players who are gone.</summary>
    public List<(TStore Store, Things Back)> TakeBack(Func<string, bool> here)
    {
        var gone = _open.Where(e => !here(e.Who)).ToList();
        _open.RemoveAll(gone.Contains);
        return gone.SelectMany(e => e.From).Select(f => (f.Store, f.Taken)).ToList();
    }

    public void Clear() => _open.Clear();
}
