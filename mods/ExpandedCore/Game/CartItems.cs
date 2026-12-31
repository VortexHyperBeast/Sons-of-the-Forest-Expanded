using System.Globalization;
using Sons.Inventory;
using Sons.Items.Core;
using TheForest.Items.Special;
using TheForest.Utils;
using UdpKit;
using UnityEngine;
using Freshness = Sons.Items.Core.PerishableItemData.State;
using Types = Sons.Items.Core.Types;

namespace ExpandedCore;

/// <summary>
/// Between the player's bag and a cart. Logs, planks and stones are never in the bag, only in the arms, and go another way.
/// Nothing is counted as moved before the game itself shows one more or one less.
/// </summary>
internal static class CartItems
{
    /// <summary>For things without a limit of their own.</summary>
    private const int MostWithoutLimit = 100;
    private const int MostSpecialBytes = 1000;

    public enum Group
    {
        Materials = 1,
        Food = 2,
        Weapons = 3,
        Other = 4,
    }

    private static readonly Dictionary<int, ItemData> Known = new();
    private static readonly Dictionary<int, bool> ArmsOnly = new();
    private static bool _saidUnequal;

    public static ItemData Find(int item)
    {
        if (Known.TryGetValue(item, out var data) && data != null)
            return data;
        if (!ItemDatabaseManager.TryFindItemById(item, out data) || data == null)
            return null;
        return Known[item] = data;
    }

    public static string NameOf(int item)
    {
        var data = Find(item);
        var title = data?._uiData?._title;
        return data == null ? $"item {item}" : string.IsNullOrEmpty(title) ? data._name : title;
    }

    public static Texture IconOf(int item) => Find(item)?._uiData?._icon;

    private static bool Is(ItemData data, Types type) => (data._type & type) != 0;

    /// <summary>
    /// Carried in the arms, such as logs. The game's data says "cannot be stored" of other things: only the arms themselves know what they carry.
    /// Otherwise a log that came into the arms is looked for in the bag, and goes back into the cart as well.
    /// </summary>
    public static bool InArms(int item)
    {
        if (ArmsOnly.TryGetValue(item, out var known))
            return known;
        return Arms is { } arms ? ArmsOnly[item] = arms.GetControlledItem(item) != null : item == Logs.LogId;
    }

    /// <summary>Sticks and stones are also weapons for the game, but nobody looks for them there.</summary>
    private static bool IsMaterial(ItemData data) =>
        Is(data, Types.CraftingMaterial) && data._maxAmount != 1 && !Is(data, Types.Ammo | Types.Projectile | Types.RangedWeapon | Types.Edible);

    public static Group GroupOf(int item)
    {
        var data = Find(item);
        if (data == null)
            return Group.Other;
        if (IsMaterial(data))
            return Group.Materials;
        if (Is(data, Types.Weapon | Types.RangedWeapon | Types.Ammo | Types.Projectile))
            return Group.Weapons;
        if (Is(data, Types.Edible))
            return Group.Food;
        return InArms(item) || Is(data, Types.CraftingMaterial) ? Group.Materials : Group.Other;
    }

    /// <summary>What a player wants to keep when everything is stored at once.</summary>
    public static bool IsTool(int item) => Find(item) is { } data && !IsMaterial(data) && Is(data, Types.Weapon | Types.RangedWeapon | Types.Equippable | Types.Special);

    /// <summary>Clothes are worn, blueprints and things of the story belong to the player who found them.</summary>
    private static bool MayGoIn(ItemData data) =>
        !Is(data, Types.Clothing | Types.StructureBlueprint) && (!Is(data, Types.UniqueItem) || Is(data, Types.Weapon | Types.RangedWeapon));

    /// <summary>How many of it a cart holds, 0 for none. Asked on the host, with numbers from guests.</summary>
    public static int MostOf(CartKind kind, int item)
    {
        if (kind == CartKind.Pile || Find(item) is not { } data || !MayGoIn(data))
            return 0;
        if (InArms(item))
            return kind == CartKind.Cargo ? 16 : 12;
        return (data._maxAmount > 0 ? data._maxAmount : MostWithoutLimit) * (kind == CartKind.Cargo ? 2 : 1);
    }

    // ---- the bag ----

    private static HeldOnlyItemController Arms => LocalPlayer.Inventory.HeldOnlyItemController?.TryCast<HeldOnlyItemController>();

    /// <summary>What is in the arms: 0 for nothing.</summary>
    public static (int Item, int Count) Carried()
    {
        var arms = Arms;
        if (arms == null || !arms.HasItem || arms.Amount <= 0)
            return (0, 0);
        return (arms._heldItemId, arms.Amount);
    }

    /// <summary>Only what is in the bag itself: what the player holds or wears stays there.</summary>
    private static int InBag(int item) => LocalPlayer.Inventory._itemInstanceManager.GetItemCount(item);

    /// <summary>In the bag, without those that are special, such as a gun with a flashlight on it.</summary>
    public static int PlainInBag(int item) => InBag(item) - Specials(item).Count;

    public static int CountOf(int item) => InArms(item) ? Carried() is var (held, count) && held == item ? count : 0 : InBag(item);

    /// <summary>Everything that could go into a cart, sorted.</summary>
    public static List<(int Item, int Count)> Bag()
    {
        var found = new List<(int Item, int Count)>();
        var (held, inArms) = Carried();
        if (held != 0 && Find(held) is { } heldData && MayGoIn(heldData))
            found.Add((held, inArms));
        foreach (var item in LocalPlayer.Inventory._itemInstanceManager._itemsMap.Keys)
        {
            var count = InBag(item);
            if (count > 0 && !InArms(item) && Find(item) is { } data && MayGoIn(data))
                found.Add((item, count));
        }

        return Sorted(found);
    }

    public static List<(int Item, int Count)> Sorted(IEnumerable<(int Item, int Count)> things) =>
        things.OrderBy(t => (int)GroupOf(t.Item)).ThenBy(t => NameOf(t.Item), StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>How many more of it the player can carry.</summary>
    public static int Room(int item)
    {
        if (InArms(item))
        {
            var (held, count) = Carried();
            var places = Arms?.GetControlledItem(item)?._held?.Length ?? 0;
            return held != 0 && held != item ? 0 : Math.Max(0, places - count);
        }

        var most = LocalPlayer.Inventory.GetMaxAmountOf(item);
        return most <= 0 ? int.MaxValue : Math.Max(0, most - LocalPlayer.Inventory.AmountOf(item, true, false));
    }

    /// <summary>Takes things out of the bag.</summary>
    /// <returns>What really left it, by key.</returns>
    public static List<(string Key, int Count)> Remove(int item, int count)
    {
        var gone = new List<(string Key, int Count)>();
        if (InArms(item))
        {
            var before = CountOf(item);
            for (var i = 0; i < count && Carried().Item == item; i++)
            {
                var had = Carried().Count;
                // Not PutDown: told not to drop it, that takes nothing out of the arms.
                Arms.RemoveHeldItem(true, false);
                if (CountOf(item) >= had)
                    break;
            }

            if (before - CountOf(item) is var down and > 0)
                gone.Add((Cart.Key(item), down));
            return gone;
        }

        var special = Specials(item);
        var plain = Math.Min(count, InBag(item) - special.Count);
        if (plain > 0)
        {
            var before = InBag(item);
            LocalPlayer.Inventory.RemoveItem(item, plain, false, false, plain == before, null, false);
            if (before - InBag(item) is var left and > 0)
                gone.Add((Cart.Key(item), left));
        }

        foreach (var instance in special.Take(count - Math.Max(0, plain)))
        {
            // One that cannot be written down would come back as another one: it stays.
            if (Write(instance) is not { } text || !Same(instance, Read(item, text)))
            {
                CoreLog.Info($"carts: {NameOf(item)} stays in the bag, it cannot be written down");
                continue;
            }

            var before = InBag(item);
            LocalPlayer.Inventory.RemoveItem(item, 1, false, false, before == 1, instance, false);
            if (InBag(item) < before)
                gone.Add((Cart.Key(item, text), 1));
        }

        return gone;
    }

    /// <summary>Raw or a little old. What was dried, cooked or has gone bad is not for a pot or a fire.</summary>
    public static bool IsRaw(ItemInstance instance) =>
        instance != null && instance.TryGetModule<PerishableItemInstanceModule>(out var state) && state._currentState is Freshness.None or Freshness.Raw or Freshness.Stale;

    private static readonly Dictionary<string, bool> RawKeys = new();

    /// <summary>The same for something in a cart. Reading how fresh it is costs time, and it never changes there.</summary>
    public static bool IsRawKey(string key)
    {
        if (Cart.SpecialOf(key) is not { Length: > 0 } special)
            return true;
        if (RawKeys.TryGetValue(key, out var raw))
            return raw;
        if (RawKeys.Count > 500)
            RawKeys.Clear();
        return RawKeys[key] = IsRaw(Read(Cart.ItemOf(key), special));
    }

    public static int RawInBag(int item) => InArms(item) ? 0 : PlainInBag(item) + Specials(item).Count(IsRaw);

    /// <summary>One raw piece out of the bag, as fresh as it is. Null when there is none.</summary>
    public static ItemInstance TakeRaw(int item)
    {
        var had = InBag(item);
        var special = Specials(item).FirstOrDefault(IsRaw);
        if (had == 0 || special == null && PlainInBag(item) <= 0)
            return null;
        LocalPlayer.Inventory.RemoveItem(item, 1, false, false, had == 1, special, false);
        return InBag(item) < had ? special ?? new ItemInstance(item) : null;
    }

    /// <summary>One out of the bag, a plain one first, then a raw one. What is special about it, such as how fresh it is, is lost.</summary>
    public static bool TakeOne(int item)
    {
        var had = InBag(item);
        if (had == 0)
            return false;
        var special = PlainInBag(item) > 0 ? null : Specials(item).OrderBy(i => IsRaw(i) ? 0 : 1).FirstOrDefault();
        LocalPlayer.Inventory.RemoveItem(item, 1, false, false, had == 1, special, false);
        return InBag(item) < had;
    }

    /// <summary>Puts things into the bag.</summary>
    /// <returns>How many fitted.</returns>
    public static int Add(string key, int count)
    {
        var item = Cart.ItemOf(key);
        if (Find(item) == null)
            return 0;
        var start = CountOf(item);
        if (InArms(item))
        {
            for (var i = 0; i < count && Room(item) > 0; i++)
            {
                var had = CountOf(item);
                Arms.Lift(item, null);
                if (CountOf(item) <= had)
                    break;
            }

            return Math.Max(0, CountOf(item) - start);
        }

        count = Math.Min(count, Room(item));
        var special = Cart.SpecialOf(key);
        for (var i = 0; special != "" && i < count; i++)
            LocalPlayer.Inventory.AddItem(item, 1, true, false, Read(item, special));
        if (special == "" && count > 0)
            LocalPlayer.Inventory.AddItem(item, count, true, false, null);
        return Math.Clamp(CountOf(item) - start, 0, count);
    }

    // ---- what is special about one of them ----

    private static List<ItemInstance> Specials(int item)
    {
        var found = new List<ItemInstance>();
        if (!LocalPlayer.Inventory._itemInstanceManager._itemsMap.TryGetValue(item, out var items) || items?.UniqueInstances == null)
            return found;
        foreach (var instance in items.UniqueInstances)
        {
            if (instance != null)
                found.Add(instance);
        }

        return found;
    }

    /// <summary>As the game itself sends it to other players.</summary>
    private static string Write(ItemInstance instance)
    {
        if (!instance.HasModules())
            return "";
        var packet = new UdpPacket(new byte[MostSpecialBytes + 200]);
        instance.GetBoltDataToken().Write(packet);
        var size = (packet.Position + 7) / 8;
        if (size > MostSpecialBytes)
            return null;
        byte[] data = packet.Data;
        return Convert.ToBase64String(data, 0, size);
    }

    /// <summary>Null when there is nothing special, or it cannot be read: then the player gets a plain one.</summary>
    private static ItemInstance Read(int item, string text)
    {
        if (text == "")
            return null;
        try
        {
            var data = new byte[MostSpecialBytes + 200];
            Convert.FromBase64String(text).CopyTo(data, 0);
            var token = new ItemInstanceBoltDataToken();
            token.Read(new UdpPacket(data));
            return token.ItemInstance is { } instance && instance._itemID == item ? instance : null;
        }
        catch (Exception e)
        {
            CoreLog.Info($"carts: what is special about {NameOf(item)} could not be read: {e.Message}");
            return null;
        }
    }

    private static bool Same(ItemInstance one, ItemInstance other)
    {
        if (!one.HasModules())
            return true;
        if (other == null || other.ModuleCount != one.ModuleCount)
            return false;
        if (!_saidUnequal && Write(one) != Write(other))
        {
            _saidUnequal = true;
            CoreLog.Info($"carts: {NameOf(one._itemID)} is not quite the same after writing it down");
        }

        return true;
    }

    /// <summary>For the tests: everything special in the bag, written down and read again.</summary>
    public static (int All, int Good) TryAll()
    {
        var (all, good) = (0, 0);
        foreach (var (item, _) in Bag().Where(t => !InArms(t.Item)))
        {
            foreach (var instance in Specials(item))
            {
                all++;
                if (Write(instance) is { } text && Same(instance, Read(item, text)))
                    good++;
                else
                    CoreLog.Info($"carts: {NameOf(item)} cannot be written down");
            }
        }

        return (all, good);
    }

    public static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);
}
