using HarmonyLib;
using Sons.Crafting.Structures;
using Sons.Gameplay.Cooking;
using Sons.Inventory;
using SonsSdk;
using UnityEngine;

namespace ExpandedCore;

/// <summary>Shelves and holders that players built, and the crates of carts. Shelves are known from the moment the game makes one, so nothing has to be searched for in the whole world.</summary>
internal static class Stores
{
    /// <summary>A place for things that everybody near by may use.</summary>
    public abstract class Store
    {
        public float Distance { get; init; }

        public abstract bool Alive { get; }
        public abstract Vector3 Place { get; }

        /// <summary>Somebody has it open and sees what is in it.</summary>
        public abstract bool Busy { get; }
        public abstract IEnumerable<int> Items { get; }
        public abstract int All(int item);

        /// <summary>Without those that are special: they would come out as plain ones.</summary>
        public abstract int Plain(int item);

        /// <summary>For the pot and the fire: plain ones and food that is raw or a little old. What was dried, cooked or has gone bad stays where it is.</summary>
        public abstract int Food(int item);

        /// <returns>How many really left it.</returns>
        public abstract int Take(int item, int count, bool food);

        /// <returns>How many fitted.</returns>
        public abstract int Put(int item, int count);
    }

    /// <summary>One place on a structure that the game itself keeps the same on every PC.</summary>
    private sealed class Shelf : Store
    {
        public StructureStorage Storage { get; init; }
        public Component Structure { get; init; }

        public override bool Alive => Storage != null && Structure != null;
        public override Vector3 Place => Storage.transform.position;
        private ItemInstanceManager Inside => Storage.ItemInstanceManager;
        public override int All(int item) => Inside.GetItemCount(item);

        public override IEnumerable<int> Items
        {
            get
            {
                var found = new List<int>();
                if (Alive && Inside != null)
                {
                    foreach (var item in Inside._itemsMap.Keys)
                        found.Add(item);
                }

                return found;
            }
        }

        public override int Plain(int item)
        {
            if (!Alive || Inside == null || !Inside._itemsMap.TryGetValue(item, out var items) || items == null)
                return 0;
            return items.Count - (items.UniqueInstances?.Count ?? 0);
        }

        public override int Food(int item) => Plain(item) + Raw(item).Count;

        private List<ItemInstance> Raw(int item)
        {
            var found = new List<ItemInstance>();
            if (!Alive || Inside == null || !Inside._itemsMap.TryGetValue(item, out var items) || items?.UniqueInstances == null)
                return found;
            foreach (var instance in items.UniqueInstances)
            {
                if (CartItems.IsRaw(instance))
                    found.Add(instance);
            }

            return found;
        }

        public override int Take(int item, int count, bool food)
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

        public override int Put(int item, int count)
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

        public override bool Busy => Structure.TryCast<ScrewStructureWithStorage>()?.IsBusy() ?? Structure.TryCast<ScrewStructureWithStorageMobile>()?.IsBusy() ?? true;
    }

    /// <summary>The crates of a golf cart or a cargo cart. Only the host changes what is in them, in its book.</summary>
    private sealed class Crates : Store
    {
        public int Id { get; init; }
        public Vector3 At { get; init; }

        private Cart Cart => Carts.Usable(Id);
        public override bool Alive => Cart != null;
        public override Vector3 Place => At;

        /// <summary>Whoever looks into a cart is told when somebody was faster.</summary>
        public override bool Busy => false;
        public override IEnumerable<int> Items => Cart?.Things.Keys.Select(ExpandedCore.Cart.ItemOf).Distinct().ToList() ?? new List<int>();
        public override int All(int item) => Cart?.CountOf(item) ?? 0;
        public override int Plain(int item) => Cart?.CountOf(item, IsPlain) ?? 0;
        public override int Food(int item) => Cart?.CountOf(item, CartItems.IsRawKey) ?? 0;
        public override int Take(int item, int count, bool food) => Carts.TakeAny(Id, item, count, food ? CartItems.IsRawKey : IsPlain);
        public override int Put(int item, int count) => Carts.PutBack(Id, item, count);
        private static bool IsPlain(string key) => ExpandedCore.Cart.SpecialOf(key) == "";
    }

    private static readonly List<StructureStorage> Known = new();

    public static int Count => Known.Count;

    public static void Reset() => Known.Clear();

    /// <summary>What crates do is compiled at its first use, also when there is no cart near.</summary>
    public static void Warm()
    {
        var none = new Crates();
        _ = none.Items.Count() + none.Plain(1) + none.Food(1) + none.Take(1, 1, true) + none.Put(1, 1);
    }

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
                found.Add(new Shelf { Storage = storage, Structure = structure, Distance = distance });
        }

        foreach (var (id, at) in Carts.UsableNear(place, reach))
            found.Add(new Crates { Id = id, At = at, Distance = Vector3.Distance(at, place) });
        return found.OrderBy(s => s.Distance).ToList();
    }

    /// <summary>Back to where it came from, otherwise to another place for it, otherwise onto the ground.</summary>
    public static void GiveBack(Store from, Things things, Vector3 player)
    {
        var place = from.Alive ? from.Place : player;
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
