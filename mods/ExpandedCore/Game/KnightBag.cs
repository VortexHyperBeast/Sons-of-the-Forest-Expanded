using HarmonyLib;
using Sons.Gameplay;
using Sons.Gui.Input;
using Sons.Inventory;
using Sons.Items.Core;
using SonsSdk;
using TheForest.Items.Inventory;
using TheForest.Utils;

namespace ExpandedCore;

/// <summary>
/// The Knight V in the hand can go into the inventory, and a click there takes it out again. It is the game's own item all the time, moved by the
/// game's own methods, so its battery, saving, dying and the network work as for a weapon. The game only never stores it: it drops it instead,
/// and throws it out of a loaded inventory. Both are lifted for the moment it takes. Every PC does this for its own player.
/// </summary>
internal sealed class KnightBag : IFeature
{
    public const int ItemId = 630;

    private const float LookEvery = 0.1f;
    private const float NoHostAnswer = 90f;

    public static readonly Type[] GameTypes = { typeof(KnightVItemController), typeof(ItemInstance), typeof(ItemInstanceManager), typeof(LinkUiElement), typeof(ItemData) };

    private static KnightBagRules.Answer _answer;
    private static bool _pressed;
    private static bool _loadChecked;
    private static int _storedTimes;
    private static int _takenTimes;

    private float _next;
    private float _heldSince;
    private float _offeredSince;
    private float _inWorldSince;
    private int _before;

    public string Name => "knight v in the inventory";
    public float Rest => _pressed || _answer == KnightBagRules.Answer.Offer ? 0f : 0.1f;

    public string Doing { get; private set; } = "";

    private static PlayerInventory Inventory => LocalPlayer.Inventory;

    public static int Stored => Inventory._itemInstanceManager.GetItemCount(ItemId);

    public static bool Holding => Inventory.RightHandItem is { } item && item._itemID == ItemId;

    public bool Prepare()
    {
        if (!LocalPlayer.IsInWorld)
            return false;
        Doing = "getting ready";
        var data = ItemDatabaseManager.ItemById(ItemId);
        CoreLog.Info($"knight v: the game's data: most {data._maxAmount}, drops when put away {data._alwaysDropOnUnequip}, cannot be stored {data._canNotBeStored}, " +
                     $"not from the inventory {data._preventEquipFromInventoryView}, falls on death {data._dropsOnDeath}, stored now {Stored}");
        if (data._maxAmount < KnightBagRules.Most)
            data._maxAmount = KnightBagRules.Most;
        data._preventEquipFromInventoryView = false;
        KnightShelf.Build(data);
        StorePrompt.Build();
        _before = Stored;
        return true;
    }

    public void Update(float now)
    {
        if (now >= _next)
        {
            _next = now + LookEvery;
            Doing = "looking";
            Look(now);
        }

        if (_answer != KnightBagRules.Answer.Offer)
            return;
        if (!_pressed && !StorePrompt.Pressed())
            return;
        _pressed = false;
        // Asked again, because the last look can be a moment old.
        if (now - _offeredSince < KnightBagRules.OfferedFor || Ask(now) != KnightBagRules.Answer.Offer)
            return;
        Doing = "storing";
        Store();
        _next = now;
    }

    public void Reset()
    {
        KnightShelf.Forget();
        StorePrompt.Hide();
        (_answer, _pressed, _loadChecked) = (KnightBagRules.Answer.Hidden, false, false);
        (_next, _heldSince, _offeredSince, _inWorldSince, _before) = (0f, 0f, 0f, 0f, 0);
        (_storedTimes, _takenTimes) = (0, 0);
    }

    private void Look(float now)
    {
        var view = LocalPlayer.CurrentView;
        if (view == PlayerInventory.PlayerViews.Inventory)
        {
            if (Stored > 0)
                KnightShelf.Watch(now);
        }
        else
        {
            KnightShelf.Closed();
        }

        if (view != PlayerInventory.PlayerViews.World || !LocalPlayer.IsInWorld)
        {
            Say(KnightBagRules.Answer.Hidden, now);
            return;
        }

        if (_inWorldSince == 0f)
            _inWorldSince = now;
        if (!Holding)
            _heldSince = 0f;
        else if (_heldSince == 0f)
            _heldSince = now;
        var stored = Stored;
        if (stored < _before && Holding)
        {
            _takenTimes++;
            CoreLog.Info("knight v: taken out of the inventory");
        }

        _before = stored;
        if (KnightBagRules.GiveBack(On(now), KnightShelf.Ready, stored) && !Holding && !LocalPlayer.IsInMidAction)
            GiveBack();
        Say(Ask(now), now);
    }

    /// <summary>A guest does not know the host's setting in the first moments: then nothing is stored, and nothing given back either.</summary>
    private bool On(float now) => Session.Ready ? Settings.KnightBagOn : now - _inWorldSince < NoHostAnswer;

    private KnightBagRules.Answer Ask(float now)
    {
        if (!Holding)
            return KnightBagRules.Answer.Hidden;
        var controller = Controller();
        return KnightBagRules.Ask(new KnightBagRules.Hands(Session.Ready && Settings.KnightBagOn, KnightShelf.Ready, controller != null, now - _heldSince,
            controller != null && (controller.IsRiding() || controller._activateRidingTriggered), LocalPlayer.IsInMidAction, OtherPrompt(), Stored));
    }

    private static KnightVItemController Controller()
    {
        var held = Inventory.RightHandItem?.ItemObject;
        return held == null ? null : held.GetComponentInChildren<KnightVItemController>();
    }

    /// <summary>The game offers something else for the same key: a door, a thing on the ground.</summary>
    private static bool OtherPrompt()
    {
        foreach (var link in LinkUiElement.LinkUiElements)
        {
            if (link != null && link.IsActive && link._uiElementId != null && link._uiElementId.StartsWith("screen.", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private void Say(KnightBagRules.Answer answer, float now)
    {
        if (answer == _answer)
            return;
        _answer = answer;
        _offeredSince = now;
        if (answer == KnightBagRules.Answer.Hidden)
            StorePrompt.Hide();
        else
            StorePrompt.Show(answer == KnightBagRules.Answer.Offer);
    }

    private static void Store()
    {
        var before = Stored;
        var data = ItemDatabaseManager.ItemById(ItemId);
        var game = Lift(data);
        try
        {
            Inventory.StashRightHandItem(true, false, false);
        }
        finally
        {
            PutBack(data, game);
        }

        if (Stored == before + 1 && !Holding)
        {
            _storedTimes++;
            CoreLog.Info("knight v: stored in the inventory");
        }
        else
        {
            CoreLog.Fail($"knight v: it was not stored, {before} before, {Stored} now, {(Holding ? "still in the hand" : "the game put it on the ground")}");
        }
    }

    /// <summary>Into the hands as from the inventory, never onto the ground, where it could fall somewhere.</summary>
    private void GiveBack()
    {
        Doing = "giving back";
        if (!Inventory.TryEquip(ItemId, false, false, false))
            return; // Swimming or busy: again at the next look.
        CoreLog.Info("knight v: out of the inventory into the hands, because it cannot stay there");
        SonsTools.ShowMessage("Expanded: the Knight V cannot be carried in the inventory here, so you have it in your hands", 8f);
    }

    private static (bool Drops, bool NotStored) Lift(ItemData data)
    {
        var game = (data._alwaysDropOnUnequip, data._canNotBeStored);
        (data._alwaysDropOnUnequip, data._canNotBeStored) = (false, false);
        return game;
    }

    private static void PutBack(ItemData data, (bool Drops, bool NotStored) game) =>
        (data._alwaysDropOnUnequip, data._canNotBeStored) = (game.Drops, game.NotStored);

    /// <summary>
    /// After loading, the game removes everything it drops when put away, from the inventory and from the backpack a dead player left behind.
    /// Also with the feature off: then it goes back into the hands instead of being lost.
    /// </summary>
    [HarmonyPatch(typeof(PlayerInventory), nameof(PlayerInventory.SanityCheckItems))]
    internal static class LoadedPatch
    {
        private static void Prefix(out (bool Drops, bool NotStored)? __state)
        {
            var data = ItemDatabaseManager.ItemById(ItemId);
            __state = data == null ? null : Lift(data);
            // It also cuts everything down to the most one may have, and runs before Prepare.
            if (data != null && data._maxAmount < KnightBagRules.Most)
                data._maxAmount = KnightBagRules.Most;
        }

        private static void Postfix((bool Drops, bool NotStored)? __state)
        {
            _loadChecked = true;
            if (__state is { } game)
                PutBack(ItemDatabaseManager.ItemById(ItemId), game);
        }
    }

    /// <summary>A right click would lay it on the crafting mat as a new one with a full battery, and nothing is made of it.</summary>
    [HarmonyPatch(typeof(InventoryLayoutItemGroup), nameof(InventoryLayoutItemGroup.OnAddItemToMat))]
    internal static class MatPatch
    {
        private static bool Prefix(InventoryLayoutItemGroup __instance) => __instance._itemId != ItemId;
    }

    // ---- for the test console ----

    public static string Test(string what)
    {
        if (what is "on" or "off")
        {
            if (BoltNetwork.isClient)
                return "FAIL the host's setting counts";
            Settings.KnightBag.Value = what == "on";
            return $"PASS carrying the Knight V is {what}";
        }

        if (Inventory == null)
            return "FAIL the player is not in a world";
        var words = what.Split(' ');
        return words[0] switch
        {
            "status" => $"{(KnightShelf.Ready ? "PASS" : "FAIL")} {Describe()}",
            "stored" when words.Length > 1 => $"{(Stored.ToString() == words[1] ? "PASS" : "FAIL")} {Describe()}",
            "held" => $"{(Holding ? "PASS" : "FAIL")} {Describe()}",
            "offered" => $"{(_answer == KnightBagRules.Answer.Offer && StorePrompt.Visible ? "PASS" : "FAIL")} {Describe()}",
            "full" => $"{(_answer == KnightBagRules.Answer.Full && StorePrompt.Visible ? "PASS" : "FAIL")} {Describe()}",
            "hidden" => $"{(_answer == KnightBagRules.Answer.Hidden && !StorePrompt.Visible ? "PASS" : "FAIL")} {Describe()}",
            "press" => Press(),
            "seen" => KnightShelf.SeenNow(),
            "click" => KnightShelf.Click(),
            "reload" => CheckLoading(),
            _ => "FAIL core knightbag status, on, off, stored 1, held, offered, full, hidden, press, seen, click, reload",
        };
    }

    private static string Press()
    {
        if (_answer != KnightBagRules.Answer.Offer)
            return $"FAIL nothing is offered: {Describe()}";
        _pressed = true;
        return "PASS as if the key was pressed";
    }

    /// <summary>The check that empties a loaded inventory, run on the one in use. It is the step where the game would lose it.</summary>
    private static string CheckLoading()
    {
        var before = Stored;
        if (before == 0)
            return "FAIL store one first";
        _loadChecked = false;
        PlayerInventory.SanityCheckItems(Inventory._itemInstanceManager);
        var data = ItemDatabaseManager.ItemById(ItemId);
        var text = $"{before} before the game's check after loading, {Stored} after it, the mod was {(_loadChecked ? "" : "not ")}asked, the game's rule is {(data._alwaysDropOnUnequip ? "back" : "NOT back")}";
        return Stored == before && _loadChecked && data._alwaysDropOnUnequip ? $"PASS {text}" : $"FAIL {text}";
    }

    private static string Describe() =>
        $"carrying {(Settings.KnightBagOn ? "on" : "off")}, stored {Stored}, in the hand {(Holding ? "yes" : "no")}, prompt {_answer} {StorePrompt.Describe()}, " +
        $"{_storedTimes} times stored, {_takenTimes} times taken out, {KnightShelf.Describe()}";
}
