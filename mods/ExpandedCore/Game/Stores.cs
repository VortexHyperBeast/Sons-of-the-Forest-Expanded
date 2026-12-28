using HarmonyLib;
using Sons.Crafting.Structures;
using Sons.Inventory;
using SonsSdk;
using UnityEngine;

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

        /// <returns>How many really left it.</returns>
        public int Take(int item, int count)
        {
            count = Math.Min(count, Plain(item));
            if (count <= 0)
                return 0;
            var before = All(item);
            Inside.RemoveItems(item, count, false);
            Show(item);
            return before - All(item);
        }

        /// <returns>How many fitted.</returns>
        public int Put(int item, int count)
        {
            if (!Alive || Inside == null)
                return 0;
            var before = All(item);
            var room = count;
            foreach (var group in Groups(item))
                room = group.MaxAmount > 0 ? Math.Min(count, group.MaxAmount - before) : count;
            if (room <= 0)
                return 0;
            Inside.TryAddItems(item, room, false);
            Show(item);
            return All(item) - before;
        }

        private IEnumerable<InWorldLayoutItemGroup> Groups(int item)
        {
            foreach (var group in Structure.GetComponentsInChildren<InWorldLayoutItemGroup>(true))
            {
                if (group != null && group.ItemId == item && group.Storage != null && group.Storage.Pointer == Storage.Pointer)
                    yield return group;
            }
        }

        /// <summary>What lies on the shelf looks as many as there are.</summary>
        private void Show(int item)
        {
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
            // Others are not kept the same on all PCs, or belong to no player.
            if (structure != null)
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
