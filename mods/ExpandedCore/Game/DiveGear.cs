using HarmonyLib;
using Sons.Items.Core;
using Sons.Save;
using Sons.Wearable.Clothing;
using TheForest.Items.Inventory;
using TheForest.Utils;

namespace ExpandedCore;

/// <summary>
/// Puts on the rebreather and the wet suit while this player swims, and gives back what was worn before.
/// Every player decides for himself. The clothes are back before every save, so no save holds the diving gear.
/// </summary>
internal sealed class DiveGear : IFeature
{
    public const int Rebreather = 444;
    private const int GoldenArmour = 572;
    private const float CheckEvery = 0.2f;
    /// <summary>The game puts an item on over some frames.</summary>
    private const float EquipTime = 2f;

    private static DiveGear _running;
    private readonly DiveTimer _timer = new();
    /// <summary>Getting into the water the game first puts away what is in the hands. Two changes at once can hang for ever.</summary>
    private const float LongestWait = 8f;
    private float _next;
    private float _unsettledSince = -1f;
    private string _doing = "";

    private bool _maskOurs;
    private float _maskSettled;
    private int _previousInSlot;

    private List<int> _before;
    private List<int> _after;
    private int _suitOn;
    private int _suit;
    private bool _looked;

    public DiveGear() => _running = this;

    public string Name => "diving gear";
    public float Rest => 0.1f;

    public string Doing => _doing;

    public static bool Swimming => LocalPlayer.FpCharacter != null && LocalPlayer.FpCharacter._isAnimControllerSwimming;

    public bool Prepare()
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld)
            return false;
        FindSuit();
        Worn();
        return true;
    }

    public void Update(float now)
    {
        if (now < _next || !Session.Ready || !LocalPlayer.IsInWorld || LocalPlayer.IsInInventory)
            return;
        _next = now + CheckEvery;
        _doing = "";

        // Taken off by hand while swimming: that wins, and nothing is put on again.
        if (_maskOurs && now > _maskSettled && !LocalPlayer.Inventory.HasInAnySlot(Rebreather))
            _maskOurs = false;

        var down = Virginia.IsDying(LocalPlayer.GameObject);
        if (Hands.Settled)
            _unsettledSince = -1f;
        else if (_unsettledSince < 0f)
            _unsettledSince = now;
        if (!down && _unsettledSince >= 0f && now - _unsettledSince < LongestWait)
            return;
        switch (_timer.Step(now, Swimming, down))
        {
            case DiveStep.Dress:
                Dress(now);
                break;
            case DiveStep.Undress:
                Undress();
                break;
        }
    }

    public void Reset()
    {
        _timer.Reset();
        _maskOurs = false;
        _before = null;
        _looked = false;
        _next = 0f;
        _unsettledSince = -1f;
    }

    private void Dress(float now)
    {
        _doing = "dressing";
        var inventory = LocalPlayer.Inventory;
        var clothes = LocalPlayer.ClothingSystem;
        if (Settings.DiveSuit.Value && _before == null)
        {
            var suit = FindSuit();
            if (suit != 0 && !clothes.IsWearingItem(suit) && !clothes.IsWearingItem(GoldenArmour) && inventory.Owns(suit))
            {
                var before = Worn();
                if (clothes.TryWearClothingPiece(suit, true))
                {
                    _before = before;
                    _after = Worn();
                    _suitOn = suit;
                    CoreLog.Info($"diving: wet suit on, was wearing {string.Join("+", before)}");
                }
            }
        }

        if (Settings.DiveRebreather.Value && !_maskOurs && !inventory.HasInAnySlot(Rebreather) && inventory.Owns(Rebreather))
        {
            var data = ItemDatabaseManager.ItemById(Rebreather);
            var slot = data._equipmentSlot;
            _previousInSlot = inventory.TryGetItemInSlot(slot, out var previous) && previous != null ? previous._itemID : 0;
            if (inventory.TryEquip(Rebreather, false, false, false))
            {
                _maskOurs = true;
                _maskSettled = now + EquipTime;
                CoreLog.Info($"diving: rebreather on (slot {slot}, held {_previousInSlot})");
            }
        }
    }

    private void Undress()
    {
        _doing = "undressing";
        var inventory = LocalPlayer.Inventory;
        if (_maskOurs)
        {
            _maskOurs = false;
            var slot = ItemDatabaseManager.ItemById(Rebreather)._equipmentSlot;
            if (inventory.HasInSlot(slot, Rebreather))
            {
                inventory.UnequipItemAtSlot(slot, false, true, false, true, false, false);
                if (_previousInSlot != 0 && inventory.IsSlotEmpty(slot))
                    inventory.TryEquip(_previousInSlot, false, false, false);
                CoreLog.Info("diving: rebreather off");
            }
        }

        if (_before == null)
            return;
        var clothes = LocalPlayer.ClothingSystem;
        var change = Outfit.Restore(_before, _after, Worn(), _suitOn, SlotOf);
        if (change is { } found)
        {
            foreach (var id in found.Remove)
                clothes.TryRemoveClothingPiece(id);
            foreach (var id in found.Wear)
                clothes.TryWearClothingPiece(id, true);
            CoreLog.Info($"diving: wet suit off, wears {string.Join("+", Worn())}");
        }

        _before = null;
    }

    private static int SlotOf(int id)
    {
        var piece = LocalPlayer.ClothingSystem.GetClothingPiece(id);
        return piece == null ? -id : (int)piece.Slot;
    }

    public static List<int> Worn()
    {
        var ids = new List<int>();
        var worn = LocalPlayer.ClothingSystem.GetCurrentClothingIds();
        if (worn == null)
            return ids;
        foreach (var id in worn)
        {
            if (id > 0)
                ids.Add(id);
        }

        return ids;
    }

    /// <summary>The item of the wet suit, by its name, 0 if the game has none.</summary>
    public int FindSuit()
    {
        if (_looked)
            return _suit;
        _looked = true;
        _suit = 0;
        foreach (var item in ItemDatabaseManager.Items)
        {
            var name = item?.Name;
            if (name == null || !IsSuitName(name) || LocalPlayer.ClothingSystem.GetClothingPiece(item._id) == null)
                continue;
            _suit = item._id;
            break;
        }

        CoreLog.Info(_suit == 0 ? "diving: no wet suit among the items" : $"diving: the wet suit is item {_suit}");
        return _suit;
    }

    private static bool IsSuitName(string name) => new[] { "wetsuit", "divingsuit", "divesuit" }
        .Any(part => name.Replace(" ", "").Contains(part, StringComparison.OrdinalIgnoreCase));

    internal static void BeforeSave()
    {
        var running = _running;
        if (running == null || !LocalPlayer.IsInWorld || running._timer.TakeOff() == DiveStep.None)
            return;
        running.Undress();
    }

    [HarmonyPatch(typeof(SaveGameManager), nameof(SaveGameManager.Save), typeof(string), typeof(string), typeof(bool))]
    internal static class SavePatch
    {
        private static void Prefix()
        {
            try
            {
                BeforeSave();
            }
            catch (Exception e)
            {
                CoreLog.Fail($"diving gear before a save: {e}");
            }
        }
    }

    /// <summary>For "core dive".</summary>
    public static string Test(string text)
    {
        if (_running == null || !LocalPlayer.IsInWorld)
            return "FAIL not in a world";
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var masked = LocalPlayer.Inventory.HasInAnySlot(Rebreather);
        var suit = _running.FindSuit();
        var suited = suit != 0 && LocalPlayer.ClothingSystem.IsWearingItem(suit);
        var worn = Worn();
        var now = $"swimming {Swimming}, rebreather on {masked}, wet suit on {suited}, wears {Describe(worn)}";
        switch (words.FirstOrDefault())
        {
            case "status":
                return $"INFO {now}, owns rebreather {LocalPlayer.Inventory.Owns(Rebreather)}, suit item {suit} owned {suit != 0 && LocalPlayer.Inventory.Owns(suit)}";
            case "mark":
                _marked = worn;
                return $"PASS marked {Describe(worn)}";
            case "expect" when words.Length > 1 && words[1] == "dressed":
                return $"{(masked && (suited || suit == 0 || !Settings.DiveSuit.Value) ? "PASS" : "FAIL")} {now}";
            case "expect" when words.Length > 1 && words[1] == "plain":
                var same = _marked != null && _marked.ToHashSet().SetEquals(worn);
                return $"{(same && !masked ? "PASS" : "FAIL")} {now}, marked {(_marked == null ? "nothing" : Describe(_marked))}";
            case "on" or "off":
                Settings.DiveRebreather.Value = Settings.DiveSuit.Value = words[0] == "on";
                return $"PASS diving gear {words[0]}";
            default:
                return "FAIL core dive status, mark, expect dressed, expect plain, on, off";
        }
    }

    private static List<int> _marked;

    private static string Describe(List<int> ids) => ids.Count == 0 ? "nothing"
        : string.Join("+", ids.OrderBy(i => i).Select(i => $"{ItemDatabaseManager.ItemById(i)?.Name}({i})"));
}
