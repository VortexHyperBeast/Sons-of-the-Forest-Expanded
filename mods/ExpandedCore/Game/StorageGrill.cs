using Sons.Gameplay.Cooking;
using TheForest.Utils;

namespace ExpandedCore;

/// <summary>
/// A fire without a pot, with the food bag open: one key lays food from storage on its free places. Which food may lie there is what the fire itself says.
/// The game lays it down as if it came from the bag, for a guest the host does it.
/// </summary>
internal static class StorageGrill
{
    private const float ScanEvery = 2f, AfterLaying = 0.5f;

    private static readonly List<(int Item, int Count, int There)> Offers = new();
    private static int _chosen;
    private static float _nextScan;

    public static int Laid { get; set; }
    public static int Count => Offers.Count;

    private static CookingSurface Open => PotBench.Fire is { } fire && fire != null && !fire.HasCookingPot ? fire : null;

    public static void Reset()
    {
        Forget();
        Laid = 0;
    }

    public static void Forget()
    {
        Offers.Clear();
        _chosen = 0;
        _nextScan = 0f;
    }

    /// <summary>True while there is an offer to be seen.</summary>
    public static bool Update(float now)
    {
        if (Open is not { } fire)
        {
            Forget();
            return false;
        }

        if (StorageCraft.IsWaiting)
            return false;
        if (now >= _nextScan)
        {
            _nextScan = now + ScanEvery;
            Look(fire);
        }

        if (Offers.Count == 0)
            return false;
        StoragePrompt.Show(Describe(Offers[_chosen]), _chosen, Offers.Count);
        if (StoragePrompt.NextPressed())
            _chosen = (_chosen + 1) % Offers.Count;
        else if (StoragePrompt.TakePressed())
            Fetch(_chosen);
        return true;
    }

    private static void Look(CookingSurface fire)
    {
        var before = _chosen < Offers.Count ? Offers[_chosen].Item : 0;
        Offers.Clear();
        _chosen = 0;
        var places = FreePlaces(fire);
        if (places == 0)
            return;
        var near = Stores.Near(LocalPlayer.Transform.position, StorageRules.Reach);
        foreach (var item in near.SelectMany(s => s.Items).Distinct().ToList())
        {
            if (!MayLie(fire, item))
                continue;
            var there = near.Sum(s => s.Food(item));
            var count = StorageRules.ForGrill(places, CartItems.RawInBag(item), CartItems.Room(item), there);
            if (count > 0)
                Offers.Add((item, count, there));
        }

        Offers.Sort((a, b) => string.Compare(CartItems.NameOf(a.Item), CartItems.NameOf(b.Item), StringComparison.OrdinalIgnoreCase));
        _chosen = Math.Max(0, Offers.FindIndex(o => o.Item == before));
    }

    /// <summary>The fire also takes sticks and leaves to burn better, those are not meant.</summary>
    private static bool MayLie(CookingSurface fire, int item) =>
        CartItems.Find(item) != null && !CartItems.InArms(item) && CartItems.GroupOf(item) == CartItems.Group.Food && !fire._stokingItems.Contains(item) && fire.TryGetAvailableCookingSpot(item, out _);

    private static int FreePlaces(CookingSurface fire)
    {
        var free = 0;
        foreach (var place in fire._cookingSurfaceHookPoints)
        {
            if (place != null && place.gameObject.activeSelf && place.enabled && place.IsAvailable())
                free++;
        }

        return free;
    }

    private static string Describe((int Item, int Count, int There) offer) => $"cook {offer.Count} {CartItems.NameOf(offer.Item)} from storage ({offer.There} there)";

    /// <returns>False when there is nothing to fetch now.</returns>
    public static bool Fetch(string name = "")
    {
        var which = name == "" ? _chosen : Offers.FindIndex(o => o.Item.ToString() == name || CartItems.NameOf(o.Item).Contains(name, StringComparison.OrdinalIgnoreCase));
        return which >= 0 && which < Offers.Count && Fetch(which);
    }

    private static bool Fetch(int which)
    {
        var (item, count, _) = Offers[which];
        return StorageCraft.Ask(new List<Things> { new(item, count) }, true, () => Lay(item, count));
    }

    /// <summary>The player may have closed the bag, or somebody else was faster at the fire: then the rest stays in the bag.</summary>
    private static void Lay(int item, int count)
    {
        _nextScan = UnityEngine.Time.realtimeSinceStartup + AfterLaying;
        Offers.Clear();
        if (Open is not { } fire)
            return;
        // Counted before: a guest sees only later that a place is taken.
        for (var free = Math.Min(count, FreePlaces(fire)); free > 0; free--)
        {
            if (CartItems.TakeRaw(item) is not { } piece)
                return;
            if (fire.TryAddItem(piece))
            {
                Laid++;
                continue;
            }

            CoreLog.Info($"storage: the fire did not take {CartItems.NameOf(item)}, it goes back into the bag");
            LocalPlayer.Inventory.AddItem(item, 1, true, false, piece);
            return;
        }
    }

    internal static string Describe() => Open == null ? "no fire without a pot open" : $"{Offers.Count} thing(s) for the fire, {FreePlaces(Open)} free place(s){(Offers.Count == 0 ? "" : $", first \"{Describe(Offers[0])}\"")}, {Laid} laid on it";
}
