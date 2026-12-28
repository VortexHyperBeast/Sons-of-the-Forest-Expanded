using HarmonyLib;
using Sons.Crafting.Structures;
using Sons.Gameplay.Cooking;
using Sons.Inventory;
using SonsSdk;
using UnityEngine;
using Freshness = Sons.Items.Core.PerishableItemData.State;

namespace ExpandedCore;

/// <summary>Shelves and holders that players built. Known from the moment the game makes one, so nothing has to be searched for in the whole world.</summary>
internal static class Stores
{
    /// <summary>One place for things, on a structure that the game itself keeps the same on every PC.</summary>
    public sealed class Store
    {
        public StructureStorage Storage;
        public Component Structure;
        public float Distance;

        public bool Alive => Storage != null && Structure != null;
        private ItemInstanceManager Inside => Storage.ItemInstanceManager;
        public int All(int item) => Inside.GetItemCount(item);

        /// <summary>Without those that are special: they would come out as plain ones.</summary>
        public int Plain(int item)
        {
            if (!Alive || Inside == null || !Inside._itemsMap.TryGetValue(item, out var items) || items == null)
                return 0;
            return items.Count - (items.UniqueInstances?.Count ?? 0);
        }

        /// <summary>For the pot: plain ones and food that is raw or a little old. What was dried, cooked or has gone bad stays where it is.</summary>
        public int Food(int item) => Plain(item) + Raw(item).Count;

        private List<ItemInstance> Raw(int item)
        {
            var found = new List<ItemInstance>();
            if (!Alive || Inside == null || !Inside._itemsMap.TryGetValue(item, out var items) || items?.UniqueInstances == null)
                return found;
            foreach (var instance in items.UniqueInstances)
            {
                if (instance != null && instance.TryGetModule<PerishableItemInstanceModule>(out var state) && state._currentState is Freshness.None or Freshness.Raw or Freshness.Stale)
                    found.Add(instance);
            }

            return found;
        }

        /// <returns>How many really left it.</returns>
        public int Take(int item, int count, bool food)
        {
            var plain = Math.Min(count, Plain(item));
            var before = All(item);
            if (plain > 0)
                Inside.RemoveItems(item, plain, false);
            if (food)
            {
                foreach (var instance in Raw(item).Take(count - plain))
                    Inside.TryRemoveItem(instance);
            }

            var gone = before - All(item);
            if (gone > 0)
                Show(item);
            return gone;
        }

        /// <returns>How many fitted.</returns>
        public int Put(int item, int count)
        {
            if (!Alive || Inside == null)
                return 0;
            var before = All(item);
            var room = count;
            var groups = 0;
            foreach (var group in Groups(item))
            {
                groups++;
                room = group.MaxAmount > 0 ? Math.Min(count, group.MaxAmount - before) : count;
            }

            // A place on a shelf holds one kind of thing: somebody may have put another one there in the meantime.
            if (room <= 0 || groups == 0 && !Inside.IsEmpty())
                return 0;
            Inside.TryAddItems(item, room, false);
            Show(item);
            return All(item) - before;
        }

        private List<InWorldLayoutItemGroup> Groups(int item)
        {
            var found = new List<InWorldLayoutItemGroup>();
            foreach (var group in Structure.GetComponentsInChildren<InWorldLayoutItemGroup>(true))
            {
                if (group != null && group.ItemId == item && group.Storage != null && group.Storage.Pointer == Storage.Pointer)
                    found.Add(group);
            }

            return found;
        }

        /// <summary>
        /// What lies there looks as many as there are. The game's own message does it, on a shelf it also makes the place free for something else.
        /// </summary>
        private void Show(int item)
        {
            Storage.OnStorageContentsChanged?.Invoke(item);
            foreach (var group in Groups(item))
                group.RefreshItems(item);
        }

        public bool Busy => Structure.TryCast<ScrewStructureWithStorage>()?.IsBusy() ?? Structure.TryCast<ScrewStructureWithStorageMobile>()?.IsBusy() ?? true;
    }

    private static readonly List<StructureStorage> Known = new();

    public static int Count => Known.Count;

    public static void Reset() => Known.Clear();

    /// <summary>Nearest first. Not for every frame.</summary>
    public static List<Store> Near(Vector3 place, float reach)
    {
        var found = new List<Store>();
        for (var i = Known.Count - 1; i >= 0; i--)
        {
            var storage = Known[i];
            if (storage == null)
            {
                Known.RemoveAt(i);
                continue;
            }

            var distance = Vector3.Distance(storage.transform.position, place);
            if (distance > reach || !storage.gameObject.activeInHierarchy)
                continue;
            Component structure = storage.GetComponentInParent<ScrewStructureWithStorage>();
            if (structure == null)
                structure = storage.GetComponentInParent<ScrewStructureWithStorageMobile>();
            // Others are not kept the same on all PCs, or belong to no player. What lies on a fire is being cooked.
            if (structure != null && structure.GetComponentInChildren<CookingSurface>(true) == null)
                found.Add(new Store { Storage = storage, Structure = structure, Distance = distance });
        }

        return found.OrderBy(s => s.Distance).ToList();
    }

    /// <summary>Back to where it came from, otherwise to another place for it, otherwise onto the ground.</summary>
    public static void GiveBack(Store from, Things things, Vector3 player)
    {
        var place = from.Alive ? from.Storage.transform.position : player;
        var left = things.Count - from.Put(things.Item, things.Count);
        if (left > 0)
        {
            foreach (var other in Near(place, StorageRules.Reach).Where(s => s.All(things.Item) > 0))
            {
                left -= other.Put(things.Item, left);
                if (left <= 0)
                    break;
            }
        }

        if (left > 0)
            Drop(things.Item, left, place);
    }

    public static void Drop(int item, int count, Vector3 place)
    {
        CoreLog.Info($"storage: {count} {CartItems.NameOf(item)} laid on the ground");
        var prefab = ItemTools.GetPickupPrefab(item);
        for (var i = 0; i < count && prefab != null; i++)
            PrinterItems.Spawn(prefab.gameObject, place + Vector3.up * (1f + 0.1f * i), Quaternion.identity);
    }

    [HarmonyPatch(typeof(StructureStorage), nameof(StructureStorage.Awake))]
    internal static class NewPatch
    {
        private static void Postfix(StructureStorage __instance) => Known.Add(__instance);
    }
}
