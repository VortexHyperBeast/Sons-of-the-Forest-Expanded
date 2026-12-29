using Sons.Cutscenes;
using Sons.Items.Core;
using TheForest.Items.Inventory;
using TheForest.Utils;

namespace ExpandedCore;

/// <summary>
/// Frees a player whose hands got stuck: the game sometimes never finishes taking an item in hand, for example when somebody gets into and out of deep water at once.
/// Everybody looks after himself, on host and guest. The item goes back into the inventory, nothing is lost or doubled.
/// </summary>
internal sealed class Hands : IFeature
{
    private const float CheckEvery = 0.5f;
    private static readonly HandsWatch Watch = new();
    private float _next;

    public string Name => "hands";
    public string Doing => "";
    public float Rest => 0.25f;

    public void Update(float now)
    {
        if (now < _next || !Session.Ready || LocalPlayer._instance == null || LocalPlayer.FpCharacter == null || LocalPlayer.Inventory == null)
            return;
        _next = now + CheckEvery;
        var busy = LocalPlayer.IsInMidAction && LocalPlayer.CurrentView == PlayerInventory.PlayerViews.World && !Virginia.IsDying(LocalPlayer.GameObject)
                   && !(CutsceneManager._instance != null && CutsceneManager.IsCutscenePlaying());
        switch (Watch.Step(now, busy, busy ? Waiting() : 0, DiveGear.Swimming, busy && Held))
        {
            case HandsWatch.Verdict.Remarkable:
                CoreLog.Info($"hands: the player is busy for {HandsWatch.Remarkable:0} s: {Describe()}");
                break;
            case HandsWatch.Verdict.Stuck when IsCaptured:
                CoreLog.Info($"hands: busy because the player is tied up: {Describe()}");
                break;
            case HandsWatch.Verdict.Stuck:
                CoreLog.Info($"hands: stuck, set free: {Describe()}");
                Free();
                CoreLog.Info($"hands: now {Describe()}");
                break;
        }
    }

    public void Reset()
    {
        Watch.Reset();
        _next = 0f;
    }

    /// <summary>
    /// After dying: the game takes the knife in hand by itself there, and cutting the rope must not be interrupted.
    /// The player always carries the script of that scene; its stage only exists while the scene plays.
    /// </summary>
    private static bool IsCaptured
    {
        get
        {
            foreach (var scene in LocalPlayer.GameObject.GetComponentsInChildren<PlayerDeathCutsceneBase>(true))
            {
                if (scene != null && !scene._isCoopPlayerProxy && scene._cutsceneStageGameObject != null)
                    return true;
            }

            return false;
        }
    }

    private static bool Held => GyroRide.Riding || LocalPlayer.FpCharacter.Sitting || LocalPlayer.FpCharacter.Locked || LocalPlayer.FpCharacter.MovementLocked;

    /// <summary>The game is not in the middle of taking something in hand or putting it on.</summary>
    public static bool Settled => !LocalPlayer.IsInMidAction && Waiting() == 0;

    private static int Waiting()
    {
        var next = LocalPlayer.Inventory._equipmentSlotsNext;
        for (var i = 0; i < next.Length; i++)
        {
            if (next[i] is { _itemID: > 0 } item)
                return item._itemID;
        }

        return 0;
    }

    private static void Free()
    {
        var inventory = LocalPlayer.Inventory;
        // Whatever still waits would finish later, on top of what is done here.
        inventory.StopAllCoroutines();
        var (slots, next) = (inventory._equipmentSlots, inventory._equipmentSlotsNext);
        for (var i = 0; i < next.Length; i++)
        {
            var item = next[i];
            if (item == null)
                continue;
            next[i] = null;
            if (slots[i] != null && slots[i].Pointer == item.Pointer || InBag(inventory, item))
                continue;
            inventory.AddItem(item._itemID, 1, true, false, item);
        }

        LocalPlayer.FpCharacter.SetIsInMidAction(false);
        Torch.ComeBack();
    }

    /// <summary>The game takes an item out of the bag before it goes into the hand.</summary>
    private static bool InBag(PlayerInventory inventory, Sons.Inventory.ItemInstance item)
    {
        var all = inventory.GetItemInstancesOfType(item._itemID);
        if (all == null)
            return false;
        foreach (var one in all)
        {
            if (one != null && one.Pointer == item.Pointer)
                return true;
        }

        return false;
    }

    public static string Describe()
    {
        var inventory = LocalPlayer.Inventory;
        var body = LocalPlayer.FpCharacter;
        var (slots, next) = (inventory._equipmentSlots, inventory._equipmentSlotsNext);
        var parts = new List<string>();
        for (var i = 0; i < next.Length; i++)
        {
            if (slots[i] != null || next[i] != null)
                parts.Add($"{(EquipmentSlot)i} {NameOf(slots[i])}{(next[i] == null ? "" : $" waits for {NameOf(next[i])}")}");
        }

        return $"busy {LocalPlayer.IsInMidAction}, {(parts.Count == 0 ? "holds nothing" : string.Join(", ", parts))}, swims {DiveGear.Swimming}, sits {body.Sitting}, " +
               $"locked {body.Locked}/{body.MovementLocked}, on the ground {body.Grounded}, view {LocalPlayer.CurrentView}";
    }

    private static string NameOf(Sons.Inventory.ItemInstance item) => item == null ? "nothing" : ItemDatabaseManager.ItemById(item._itemID)?.Name ?? $"item {item._itemID}";

    /// <summary>For tests: "hands status", "hands free" (not busy) and "hands hang", which makes the player as stuck as the game did.</summary>
    public static string Test(string text)
    {
        if (LocalPlayer._instance == null)
            return "FAIL not in a world";
        switch (text)
        {
            case "status":
                return $"INFO {Describe()}";
            case "free":
                return $"{(Settled ? "PASS" : "FAIL")} {Describe()}";
            case "hang":
                var left = LocalPlayer.Inventory.LeftHandItem;
                if (left == null)
                    return "FAIL take something in the left hand first";
                var slot = (int)EquipmentSlot.LeftHand;
                LocalPlayer.Inventory._equipmentSlotsNext[slot] = left;
                LocalPlayer.FpCharacter.SetIsInMidAction(true);
                return $"PASS {Describe()}";
            default:
                return "FAIL core hands status, free, hang";
        }
    }
}
