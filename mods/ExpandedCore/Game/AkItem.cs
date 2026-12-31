using Sons.Gameplay;
using Sons.Items.Core;
using Sons.Player;
using Sons.Weapon;
using SonsSdk;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ExpandedCore;

/// <summary>
/// The AK-74 as an item of its own: a copy of the game's rifle with another number, name, picture and magazine. So holding it, its ammunition, saving
/// what is loaded, dropping it and showing it to others are done by the game.
/// </summary>
internal static class AkItem
{
    // Saved in worlds and sent between players: never change them.
    public const int Id = 8395;
    private const int PickupPrefab = 8390760;

    public const int Rifle = 361;
    public const int Rounds = 387;
    public const string Name = "AK-74M";
    private const string Description = "Thirty rounds, fully automatic, and it hits harder than the hunting rifle. Uses rifle ammo.";

    // On the mat of the opened inventory, behind the parts of the 3D printer.
    private static readonly Vector3 Slot = new(-2.45f, 0f, 0.7f);

    private static readonly List<UnityEngine.Events.UnityEventBase> Kept = new();
    private static ItemData _data;

    public static bool Ready => _data != null && ItemTools.IsItemRegistered(Id);

    /// <summary>Has to be done before the game reads an inventory from a save. Again in each world, what is there already stays.</summary>
    public static void Register()
    {
        AkModel.Load();
        if (!ItemDatabaseManager._instance || !AkModel.Ready)
            return;
        if (!Ready)
            Make(ItemDatabaseManager.ItemById(Rifle));
        var rounds = ItemDatabaseManager.ItemById(Rounds);
        if (rounds != null && rounds._maxAmount < AkRules.RoundsInBag)
            rounds._maxAmount = AkRules.RoundsInBag;
    }

    private static void Make(ItemData rifle)
    {
        if (rifle == null || rifle._heldPrefab == null || rifle._pickupPrefab == null)
            throw new InvalidOperationException("the game's rifle was not found");
        var data = Object.Instantiate(rifle);
        data.name = "Ak74mItemData";
        data.hideFlags = HideFlags.HideAndDontSave;
        data._id = Id;
        data._name = data._editorName = "Ak74m";
        data._aliases = new Il2CppSystem.Collections.Generic.List<string>();
        data._aliases.Add("ak");
        data._aliases.Add("ak74");
        data._hasFirstLook = false;
        // The quick select bag has a place for each of the game's own weapons, and none for this one. A key works.
        data._allowQuickSelect = false;
        data._canBeHotKeyed = true;
        data.AmmoDamageMult = rifle.AmmoDamageMult * AkRules.MoreDamage;
        var icon = PrinterItems.Picture("AkIcon");
        var looks = data._uiData;
        looks._itemId = Id;
        looks._title = looks._titlePlural = Name;
        looks._translationKey = $"I_{Id}";
        looks._description = Description;
        looks._icon = looks._outlineIcon = icon;
        data._heldPrefab = Held(rifle);
        data._pickupPrefab = Pickup(rifle);
        ItemTools.RegisterItem(data, true);
        LocalizationTools.ItemsTable.AddEntry($"I_{Id}_PLURAL", Name);
        _data = data;
        CoreLog.Info($"ak: item {Id} is made, the game's rifle holds {rifle._heldPrefab.GetComponent<RangedWeapon>()._ammo._maxCount}, damage x{rifle.AmmoDamageMult:0.##}");
    }

    private static Transform Held(ItemData rifle)
    {
        var held = Object.Instantiate(rifle._heldPrefab.gameObject, PrinterItems.Holder);
        held.name = "Ak74mHeld";
        held.GetComponent<HeldItemIdentifier>()._itemId = Id;
        var weapon = held.GetComponent<RangedWeapon>();
        weapon._weaponItemId = Id;
        weapon._ammo._maxCount = AkRules.Magazine;
        return held.transform;
    }

    /// <summary>The rifle's own, because it also keeps what is loaded.</summary>
    private static Transform Pickup(ItemData rifle)
    {
        var thing = Object.Instantiate(rifle._pickupPrefab.gameObject, PrinterItems.Holder);
        thing.name = "Ak74mPickup";
        var pickup = thing.GetComponent<PickUp>();
        pickup._itemId = Id;
        pickup._itemDataCached = null;
        pickup._destroyIfAlreadyOwned = pickup._hideIfAlreadyOwned = false;
        var sound = thing.GetComponent<ObjectPhysicsInteractionSfx>();
        if (sound != null)
            sound._itemId = Id;
        var shown = pickup._itemRenderable;
        var model = AkModel.Lying(shown.gameObject.layer);
        model.transform.SetParent(shown.transform, false);
        var box = model.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.045f, 0f);
        box.size = new Vector3(0.24f, 0.07f, 0.92f);
        Object.DestroyImmediate(shown);
        PrinterItems.Network(thing, PickupPrefab);
        return thing.transform;
    }

    /// <summary>The inventory is a new one in each game.</summary>
    public static void LayOut()
    {
        if (!Ready || !LocalPlayer.Inventory || ItemTools.GetInventoryLayoutItemGroup(Id))
            return;
        var model = AkModel.Lying(LayerMask.NameToLayer("Inventory"));
        var box = model.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.045f, 0f);
        box.size = new Vector3(0.24f, 0.09f, 0.95f);
        new ItemTools.ItemBuilder(model, _data, true).AddInventoryItem(Slot);
        Object.Destroy(model);
        var group = ItemTools.GetInventoryLayoutItemGroup(Id);
        group.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        // RedLoader leaves these empty, see PrinterItems.
        foreach (var part in group.GetComponentsInChildren<Endnight.Rendering.AssetReferenceRenderable>(true))
        {
            Kept.Add(part.__onRenderableLoaded_k__BackingField = new UnityEngine.Events.UnityEvent<Transform>());
            Kept.Add(part.__onRenderableUnloaded_k__BackingField = new UnityEngine.Events.UnityEvent());
        }
    }

    /// <summary>Each player's hands have a list of where things are held. The AK is held where the rifle is.</summary>
    public static void TeachHands(InventoryProps hands)
    {
        if (hands == null || hands._propDefinitions == null || !Ready)
            return;
        Transform place = null;
        for (var i = 0; i < hands._propDefinitions.Count; i++)
        {
            var known = hands._propDefinitions[i];
            if (known == null)
                continue;
            if (known._itemId == Id)
                return;
            if (known._itemId == Rifle)
                place = known._heldLocator;
        }

        if (place == null)
            CoreLog.Info("ak: the hands do not say where the rifle is held");
        hands._propDefinitions.Add(new InventoryProps.PropDefinition { _heldLocator = place, _itemId = Id });
    }
}
