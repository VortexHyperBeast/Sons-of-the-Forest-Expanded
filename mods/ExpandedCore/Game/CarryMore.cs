using HarmonyLib;
using Sons.Items.Core;
using TheForest.Items.Inventory;
using TheForest.Utils;

namespace ExpandedCore;

/// <summary>
/// More of everything fits into the bag, except ammunition and what is thrown or fired. Only the game's own number of each item is raised, on
/// every PC to the host's choice. Logs are another matter: <see cref="Logs"/>. The rules: <see cref="CarryRules"/>.
/// </summary>
internal sealed class CarryMore : IFeature
{
    private const float LookEvery = 1f, WithoutHost = 20f;

    private static readonly Dictionary<int, (ItemData Data, int Usual)> Items = new();
    private static int _times = 1;
    private float _nextLook, _inWorldSince;

    public string Name => "carry more";
    public float Rest => 0.1f;
    public string Doing { get; private set; } = "";

    /// <summary>What an item is, for the rules.</summary>
    internal static Sort SortOf(ItemData data) => (Sort)(int)data._type;

    /// <summary>The game's own most of an item, whatever this feature has made of it.</summary>
    internal static int UsualMost(ItemData data) => Items.TryGetValue(data._id, out var known) ? known.Usual : data._maxAmount;

    /// <summary>
    /// While a world loads, the game cuts everything down to the most one may have. A guest does not know the host's choice yet, so until then the
    /// highest one counts, and nothing is lost.
    /// </summary>
    internal static void BeforeLoad() => Apply(CarryRules.Most);

    public void Update(float now)
    {
        if (now < _nextLook)
            return;
        _nextLook = now + LookEvery;
        if (!LocalPlayer.IsInWorld)
        {
            _inWorldSince = now;
            return;
        }

        if (!Session.Ready)
        {
            // A host without the mod: as in the game.
            if (now - _inWorldSince > WithoutHost)
                Apply(1);
            return;
        }

        Doing = "sets the limits of the bag";
        Apply(Settings.CarryTimes);
    }

    public void Reset()
    {
        // The game keeps the items until it is closed.
        Apply(1);
        _nextLook = _inWorldSince = 0f;
    }

    private static void Apply(int times)
    {
        if (times == _times && (times == 1 || Items.Count > 0))
            return;
        if (Items.Count == 0)
            Find();
        foreach (var (data, usual) in Items.Values)
        {
            if (data != null)
                data._maxAmount = CarryRules.Limit(SortOf(data), usual, times);
        }

        _times = times;
        CoreLog.Info($"carry more: {Items.Count} kinds of things, x{times}");
    }

    private static void Find()
    {
        foreach (var data in ItemDatabaseManager.Items)
        {
            // What is carried in the arms has places on the body, and what cannot be stored is never in the bag.
            if (data == null || data._canNotBeStored || data._alwaysDropOnUnequip || data._isVolumeContainer || !CarryRules.Grows(SortOf(data), data._maxAmount))
                continue;
            Items[data._id] = (data, data._maxAmount);
        }

        CoreLog.Info($"carry more: {string.Join(", ", Items.Values.Select(i => $"{i.Data._name} {i.Usual}"))}");
    }

    [HarmonyPatch(typeof(PlayerInventory), nameof(PlayerInventory.SanityCheckItems))]
    internal static class LoadedPatch
    {
        private static void Prefix()
        {
            if (!LocalPlayer.IsInWorld)
                BeforeLoad();
        }
    }

    internal static int IdOf(string text) => int.TryParse(text, out var id) ? id : ItemDatabaseManager.ItemIdByName(text);

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (words.FirstOrDefault())
        {
            case "status":
                return $"INFO x{_times}, the host's choice x{Settings.CarryTimes}, {Items.Count} kinds of things";
            case "times" when words.Length == 2 && int.TryParse(words[1], out var times) && times is >= 1 and <= CarryRules.Most && !BoltNetwork.isClient:
                Settings.CarryMore.Value = times;
                Apply(times);
                return $"PASS x{times}";
            case "most" when words.Length == 3 && int.TryParse(words[2], out var most):
                var id = IdOf(words[1]);
                var now = LocalPlayer.Inventory.GetMaxAmountOf(id);
                return $"{(id > 0 && now == most ? "PASS" : "FAIL")} {words[1]}: at most {now}";
            case "grown" when words.Length == 3 && words[2] is "yes" or "no":
                var item = ItemDatabaseManager.ItemById(IdOf(words[1]));
                return item == null ? $"FAIL no item {words[1]}"
                    : $"{(item._maxAmount == UsualMost(item) * (words[2] == "yes" ? _times : 1) && Items.ContainsKey(item._id) == (words[2] == "yes") ? "PASS" : "FAIL")} {words[1]}: {item._maxAmount}, in the game {UsualMost(item)}, {SortOf(item)}";
            default:
                return "FAIL core carry status, times 2, most Stick 40, grown Stick yes, grown 9mmAmmo no";
        }
    }
}
