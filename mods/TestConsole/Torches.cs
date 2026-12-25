using Construction;
using Sons.Crafting.Structures;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Everything around the core's torches: takes them out in every way a player does, and builds the ones that stand and hang.</summary>
internal static class Torches
{
    private const string Item = "Torch";
    private const float LightTime = 12f;
    private const float Around = 40f;

    public static IEnumerable<Step> Run(string[] words)
    {
        World.RequireWorld();
        return words.FirstOrDefault() switch
        {
            null => Held(() => CoreCommands.Run("torch take")),
            "right" => Held(TakeRight),
            "with" => With(string.Join(' ', words.Skip(1))),
            "bag" => Bag(),
            "swim" => Swim(),
            "build" => Build(words.Skip(1).FirstOrDefault()),
            _ => throw new CommandFailed("torch, torch right, torch with modern axe, torch bag, torch swim, torch build standing, torch build wall"),
        };
    }

    private static PlayerInventory Inventory => LocalPlayer.Inventory;

    private static bool Burns => CoreCommands.Ask("torch held").StartsWith("PASS");

    private static IEnumerable<Step> Held(Action how)
    {
        if (World.Amount(World.FindItem(Item)._id) == 0)
        {
            foreach (var step in World.Give(Item, 1))
                yield return step;
            yield return Step.Wait(1f);
        }

        how();
        yield return Step.WaitUpTo(LightTime, () => Burns);
        CoreCommands.Run("torch held");
    }

    /// <summary>As from the inventory: the game puts it into the right hand, and the core has to move it.</summary>
    private static void TakeRight()
    {
        if (!Inventory.TryEquip(World.FindItem(Item)._id, false, true, false))
            throw new CommandFailed("the game did not take the torch into the right hand");
    }

    private static IEnumerable<Step> With(string name)
    {
        var item = World.FindItem(name);
        if (World.Amount(item._id) == 0)
        {
            foreach (var step in World.Give(name, 1))
                yield return step;
        }

        Inventory.TryEquip(item._id, false, false, false);
        yield return Step.Until($"{item.Name} in the right hand", 10f, () => Inventory.IsRightHandHolding(item._id));
        yield return Step.WaitUpTo(LightTime, () => Burns);
        CoreCommands.Run("torch held");
    }

    private static IEnumerable<Step> Bag()
    {
        Inventory.Open();
        yield return Step.Until("the inventory to open", 8f, () => LocalPlayer.IsInInventory);
        yield return Step.Wait(3f);
        Inventory.Close(false);
        yield return Step.Until("the inventory to close", 8f, () => !LocalPlayer.IsInInventory);
        yield return Step.WaitUpTo(LightTime, () => Burns);
        CoreCommands.Run("torch held");
    }

    private static IEnumerable<Step> Swim()
    {
        var back = LocalPlayer.Transform.position + Vector3.up * 0.5f;
        PlayerTeleportUtil.GotoPosition(Stuck.FindWater(back));
        yield return Step.WaitUpTo(12f, () => LocalPlayer.InWater);
        var wet = LocalPlayer.InWater;
        yield return Step.WaitUpTo(6f, () => !Burns);
        var burned = Burns;
        ConsoleLog.Info($"in water {wet}, under water {LocalPlayer.IsUnderwater}, torch: {CoreCommands.Ask("torch status")}");
        PlayerTeleportUtil.GotoPosition(back);
        yield return Step.WaitUpTo(LightTime * 2, () => !LocalPlayer.InWater && Burns);
        if (!wet)
            throw new CommandFailed("the player did not get into deep water");
        if (burned)
            throw new CommandFailed("the torch went on burning in the water");
        CoreCommands.Run("torch held");
    }

    private static IEnumerable<Step> Build(string what)
    {
        World.RequireHost();
        var wanted = what switch
        {
            "standing" => "StandingFire",
            "wall" => "WallTorch",
            _ => throw new CommandFailed("torch build standing or torch build wall"),
        };
        var system = StructureCraftingSystem.TryGetInstance(out var crafting) ? crafting : throw new CommandFailed("the game's building system was not found");
        var recipes = new List<StructureRecipe>();
        foreach (var recipe in system._recipeDatabase.Recipes)
        {
            if (recipe != null)
                recipes.Add(recipe);
        }

        var chosen = recipes.FirstOrDefault(r => r.name.Contains(wanted, StringComparison.OrdinalIgnoreCase))
                     ?? throw new CommandFailed($"no blueprint with {wanted}, with fire or torch: {string.Join(", ", recipes.Select(r => r.name).Where(n => n.Contains("fire", StringComparison.OrdinalIgnoreCase) || n.Contains("torch", StringComparison.OrdinalIgnoreCase)))}");
        var place = Enemies.DryPlace(LocalPlayer.Transform.position, new Vector2(3f, 8f)) ?? throw new CommandFailed("no dry ground around this player");
        var before = Count(wanted);
        system.PlaceStructureNode(chosen, place, Quaternion.identity, false, default, true, false, null);
        yield return Step.WaitUpTo(20f, () => Count(wanted) > before);
        yield return Step.Wait(2f);
        if (Count(wanted) <= before)
            throw new CommandFailed($"{chosen.name} was not built at {World.Format(place)}");
        ConsoleLog.Info($"built {chosen.name} at {World.Format(place)}");
    }

    private static int Count(string name)
    {
        var me = LocalPlayer.Transform.position;
        return UnityEngine.Object.FindObjectsOfType<StructureElement>().Count(e => e.name.StartsWith(name) && Vector3.Distance(e.transform.position, me) < Around);
    }
}
