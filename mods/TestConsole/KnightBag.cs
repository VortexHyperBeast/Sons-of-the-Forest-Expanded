using Sons.Gameplay;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ExpandedTestConsole;

/// <summary>Carrying the Knight V in the inventory. Counts by itself what is in the hand, in the inventory and on the ground: none may be lost or doubled.</summary>
internal static class KnightBag
{
    private const int ItemId = 630;
    private const float Near = 25f;
    private const float Wait = 12f;
    private const int KeyE = 19; // UnityEngine.InputSystem.Key.E
    private const string Usage = "knightbag give, second, store, key, open, close, take, drop, drain, charge, count 1, clear";

    private static float _charge = -1f;

    private static PlayerInventory Inventory => LocalPlayer.Inventory;
    private static int Stored => Inventory._itemInstanceManager.GetItemCount(ItemId);
    private static bool Holding => Inventory.RightHandItem is { } item && item._itemID == ItemId;
    private static bool InWorld => LocalPlayer.CurrentView == PlayerInventory.PlayerViews.World;

    public static IEnumerable<Step> Run(string[] words)
    {
        World.RequirePlaying();
        var steps = words.FirstOrDefault() switch
        {
            "give" => Give(),
            "second" => Second(),
            "store" => Store(() => CoreCommands.Run("knightbag press")),
            "key" => Store(TapKey),
            "open" => View(true),
            "close" => View(false),
            "take" => Take(),
            "drop" => Drop(),
            "drain" => Drain(),
            "charge" => Charge(),
            "count" when words.Length > 1 && int.TryParse(words[1], out var wanted) => Count(wanted),
            "clear" => Clear(),
            _ => throw new CommandFailed(Usage),
        };
        // An inventory left open by a failed step must not spoil the next ones.
        return words[0] is "open" or "close" or "take" or "count" or "charge" || InWorld ? steps : View(false).Concat(steps);
    }

    private static IEnumerable<Step> Give()
    {
        if (!Holding)
        {
            if (Stored > 0)
                throw new CommandFailed("one is stored already: knightbag take, or knightbag second");
            Inventory.AddItem(ItemId, 1, false, false, null);
            yield return Step.WaitUpTo(3f, () => Holding);
            if (!Holding)
                Inventory.TryEquip(ItemId, false, false, false);
        }

        yield return Step.Until("the Knight V in the hand", Wait, () => Holding);
        yield return Step.Wait(2f);
        ConsoleLog.Info(Describe());
    }

    /// <summary>One more while one is stored. The game may put it into the hand, onto the ground or refuse it: all are fine, as long as none is gone.</summary>
    private static IEnumerable<Step> Second()
    {
        if (Stored != 1)
            throw new CommandFailed($"store one first: {Describe()}");
        var before = Total();
        Inventory.AddItem(ItemId, 1, false, false, null);
        yield return Step.Wait(4f);
        if (Stored != 1 || Total() < before || Total() > before + 1)
            throw new CommandFailed($"{before} before: {Describe()}");
        ConsoleLog.Info($"{before} before: {Describe()}");
    }

    private static IEnumerable<Step> Store(Action press)
    {
        var before = Total();
        yield return Step.Until("the prompt", Wait, () => CoreCommands.Ask("knightbag offered").StartsWith("PASS"));
        yield return Step.Wait(0.5f); // As a player, who has to see it first.
        press();
        yield return Step.Until($"it in the inventory, {before} before", 6f, () => Stored == 1 && !Holding);
        yield return Step.Wait(1.5f);
        Same(before);
    }

    private static IEnumerable<Step> View(bool open)
    {
        if (open && InWorld)
            Inventory.Open();
        else if (!open && !InWorld)
            Inventory.Close(true);
        yield return Step.Until(open ? "the open inventory" : "the closed inventory", Wait, () => open ? LocalPlayer.CurrentView == PlayerInventory.PlayerViews.Inventory : InWorld);
        yield return Step.Wait(1.5f);
    }

    /// <summary>As with the mouse: opens the inventory, points at it and clicks.</summary>
    private static IEnumerable<Step> Take()
    {
        var before = Total();
        foreach (var step in View(true))
            yield return step;
        // The mod may have to wake or make its place first.
        yield return Step.WaitUpTo(Wait, () => CoreCommands.Ask("knightbag seen").StartsWith("PASS"));
        yield return Step.Wait(0.5f);
        var clicked = CoreCommands.Ask("knightbag click");
        if (!clicked.StartsWith("PASS"))
        {
            foreach (var step in View(false))
                yield return step;
            throw new CommandFailed($"{clicked}; {Describe()}");
        }

        ConsoleLog.Info(clicked);
        yield return Step.Until("it in the hand and the inventory closed", Wait, () => Holding && InWorld);
        yield return Step.Wait(2f);
        if (Stored != 0)
            throw new CommandFailed($"still stored: {Describe()}");
        Same(before);
    }

    private static IEnumerable<Step> Drop()
    {
        if (!Holding)
            throw new CommandFailed($"not in the hand: {Describe()}");
        var before = Total();
        Inventory.DropRightHandItem(false);
        yield return Step.Until("it on the ground", Wait, () => !Holding && OnGround() > 0);
        yield return Step.Wait(1f);
        Same(before);
    }

    /// <summary>A full one would not show that the charge is kept.</summary>
    private static IEnumerable<Step> Drain()
    {
        var controller = Controller();
        // How much one unit is, only the game knows.
        for (var amount = 0.1f; amount < 2000f && controller.PowerFactorRemaining > 0.8f; amount *= 2f)
        {
            controller.DrainPower(amount);
            yield return Step.Wait(0.1f);
        }

        _charge = controller.PowerFactorRemaining;
        if (_charge > 0.99f)
            throw new CommandFailed($"the battery is still full ({_charge:0.00})");
        ConsoleLog.Info($"battery {_charge:0.00}, noted for \"knightbag charge\"");
    }

    private static IEnumerable<Step> Charge()
    {
        var now = Controller().PowerFactorRemaining;
        var text = $"battery {now:0.00}, it was {_charge:0.00}";
        if (_charge < 0f || Mathf.Abs(now - _charge) > 0.03f)
            throw new CommandFailed(text);
        ConsoleLog.Info(text);
        yield break;
    }

    private static IEnumerable<Step> Count(int wanted)
    {
        if (Total() != wanted)
            throw new CommandFailed($"{wanted} wanted: {Describe()}");
        ConsoleLog.Info(Describe());
        yield break;
    }

    /// <summary>For the next test: none in the inventory, the hand or on the ground near the player.</summary>
    private static IEnumerable<Step> Clear()
    {
        if (Holding)
        {
            Inventory.DropRightHandItem(false);
            yield return Step.WaitUpTo(Wait, () => !Holding);
            yield return Step.Wait(1f);
        }

        if (Stored > 0)
            Inventory.RemoveItem(ItemId, Stored, false, false, true, null, false);
        foreach (var lying in Lying())
        {
            if (BoltNetwork.isRunning && lying.GetComponentInParent<BoltEntity>() is { } entity && entity.isAttached)
            {
                if (entity.isOwner)
                    BoltNetwork.Destroy(entity.gameObject);
            }
            else
            {
                UnityEngine.Object.Destroy(lying.gameObject);
            }
        }

        yield return Step.Wait(2f);
        ConsoleLog.Info(Describe());
    }

    private static void Same(int before)
    {
        if (Total() != before)
            throw new CommandFailed($"{before} before: {Describe()}");
        ConsoleLog.Info(Describe());
    }

    private static KnightVItemController Controller()
    {
        var held = Holding ? Inventory.RightHandItem.ItemObject : null;
        var controller = held == null ? null : held.GetComponentInChildren<KnightVItemController>();
        return controller != null ? controller : throw new CommandFailed($"not in the hand: {Describe()}");
    }

    private static int Total() => (Holding ? 1 : 0) + Stored + OnGround();

    private static int OnGround() => Lying().Count;

    private static List<PickUp> Lying() => UnityEngine.Object.FindObjectsOfType<PickUp>()
        .Where(p => p._itemId == ItemId && Vector3.Distance(p.transform.position, LocalPlayer.Transform.position) < Near).ToList();

    private static string Describe() => $"in the hand {(Holding ? 1 : 0)}, in the inventory {Stored}, on the ground near {OnGround()}, view {LocalPlayer.CurrentView}";

    /// <summary>
    /// The key E as the keyboard itself would report it, given to the game's input: goes through the game's own action, and the window need not be in front.
    /// </summary>
    private static void TapKey()
    {
        var keyboard = Keyboard.current ?? throw new CommandFailed("the game knows no keyboard");
        // Without the focus the game switches the keyboard off.
        if (!keyboard.enabled)
            InputSystem.EnableDevice(keyboard);
        var now = Time.realtimeSinceStartupAsDouble;
        Send(keyboard, true, now - 0.06);
        Send(keyboard, false, now - 0.01);
    }

    private static unsafe void Send(Keyboard keyboard, bool down, double time)
    {
        const int head = 20; // What every event begins with: kind, size, device, time, number.
        const int keys = 24;
        var size = keys + (int)keyboard.stateBlock.alignedSizeInBytes;
        var memory = stackalloc byte[size];
        new Span<byte>(memory, size).Clear();
        *(int*)memory = 'S' << 24 | 'T' << 16 | 'A' << 8 | 'T';
        *(ushort*)(memory + 4) = (ushort)size;
        *(ushort*)(memory + 6) = (ushort)keyboard.deviceId;
        *(double*)(memory + 8) = time;
        *(int*)(memory + head) = 'K' << 24 | 'E' << 16 | 'Y' << 8 | 'S';
        if (down)
            memory[keys + KeyE / 8] = 1 << (KeyE % 8);
        var pointer = default(InputEventPtr);
        *(byte**)&pointer = memory;
        InputSystem.QueueEvent(pointer); // Copies it.
    }
}
