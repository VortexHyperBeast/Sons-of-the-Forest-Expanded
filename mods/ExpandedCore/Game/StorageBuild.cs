using Construction;
using HarmonyLib;
using TheForest.Utils;

namespace ExpandedCore;

/// <summary>
/// Houses of free logs: when the last log on the shoulder was built in and more of them lie in storage near by, one key brings the next ones.
/// It never comes by itself, a player may be done with building.
/// </summary>
internal static class StorageBuild
{
    /// <summary>The offer stays this long after the last piece.</summary>
    private const float Stays = 25f, ScanEvery = 1f;

    private static int _item, _count;
    private static float _until, _nextScan;

    public static int Pieces { get; private set; }

    public static void Reset()
    {
        _item = _count = Pieces = 0;
        _until = _nextScan = 0f;
    }

    /// <summary>This player has built in one of these.</summary>
    internal static void Used(int item, float now)
    {
        Pieces++;
        _item = item;
        _until = now + Stays;
        _nextScan = 0f;
    }

    /// <summary>True while there is an offer to be seen.</summary>
    public static bool Update(float now)
    {
        if (_item == 0)
            return false;
        if (now > _until)
        {
            _item = 0;
            return false;
        }

        if (LocalPlayer.IsInMidAction || StorageCraft.IsWaiting || CartItems.CountOf(_item) > 0)
            return false;
        if (now >= _nextScan)
        {
            _nextScan = now + ScanEvery;
            var near = Stores.Near(LocalPlayer.Transform.position, StorageRules.Reach).Sum(s => s.Plain(_item));
            _count = StorageRules.ForFreeBuilding(CartItems.InArms(_item), 0, CartItems.Room(_item), near);
            Text = $"take {_count} {CartItems.NameOf(_item)} from storage ({near} there)";
        }

        if (_count == 0)
            return false;
        StoragePrompt.Show(Text, 0, 1, hold: true);
        if (StoragePrompt.TakePressed())
            Fetch();
        return true;
    }

    private static string Text { get; set; } = "";

    /// <returns>False when there is nothing to fetch now.</returns>
    internal static bool Fetch()
    {
        if (_item == 0 || _count == 0)
            return false;
        var item = _item;
        _nextScan = 0f;
        return StorageCraft.Ask(new List<Things> { new(item, _count) }, false, () =>
        {
            // Logs are on the shoulder already. Sticks and the like have to be in the hand to go on building.
            if (!CartItems.InArms(item))
                LocalPlayer.Inventory.TryEquip(item, false, false, false);
        });
    }

    internal static string Describe() => $"{Pieces} pieces built in, last item {_item}, offers {_count}";

    /// <summary>The one place where building without a blueprint takes something from the player.</summary>
    [HarmonyPatch(typeof(ConstructionManager.ItemManager), nameof(ConstructionManager.ItemManager.ConsumeModuleProfileItem))]
    internal static class UsePatch
    {
        private static void Prefix(ConstructionManager.ItemManager __instance, out int __state)
        {
            var piece = __instance.Manager?.ActiveModuleState?.ActiveElementItemData;
            __state = piece == null ? 0 : piece._id;
        }

        private static void Postfix(bool __result, int __state)
        {
            if (__result && __state != 0)
                Used(__state, UnityEngine.Time.realtimeSinceStartup);
        }
    }
}
