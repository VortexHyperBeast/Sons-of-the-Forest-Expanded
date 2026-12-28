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
            "lighter" => GiveLighter(),
            "hang" => Hang(),
            "dip" => Swim(0f),
            "right" => Held(TakeRight),
            "with" => With(string.Join(' ', words.Skip(1))),
            "bag" => Bag(),
            "swim" => Swim(6f),
            "build" => Build(words.Skip(1).FirstOrDefault()),
            _ => throw new CommandFailed("torch, torch right, torch with modern axe, torch bag, torch swim, torch dip (in and out at once), torch hang, torch lighter, torch build standing, torch build wall"),
        };
    }

    private static PlayerInventory Inventory => LocalPlayer.Inventory;

    private static bool Burns => CoreCommands.Ask("torch held").StartsWith("PASS");

    private static IEnumerable<Step> Held(Action how)
    {
        foreach (var step in GiveLighter())
            yield return step;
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

    /// <summary>A new test world has skipped the crash, where every player finds the lighter.</summary>
    private static IEnumerable<Step> GiveLighter()
    {
        var id = PlayerInventory.GetPrimaryLighterId();
        if (World.Amount(id) > 0)
            yield break;
        Inventory.AddItem(id, 1, true, false, null);
        yield return Step.Until("the lighter in the inventory", 5f, () => World.Amount(id) > 0);
        ConsoleLog.Info($"the lighter ({id}) was missing, given");
    }

    /// <param name="stay">Long enough for the game to change the hands. 0: out again at once, which once left the player busy for ever.</param>
    private static IEnumerable<Step> Swim(float stay)
    {
        var back = LocalPlayer.Transform.position + Vector3.up * 0.5f;
        PlayerTeleportUtil.GotoPosition(Stuck.FindWater(back));
        yield return Step.WaitUpTo(12f, () => LocalPlayer.InWater);
        var wet = LocalPlayer.InWater;
        yield return Step.Wait(stay);
        yield return Step.WaitUpTo(6f, () => !Burns);
        var burned = Burns;
        ConsoleLog.Info($"in water {wet}, under water {LocalPlayer.IsUnderwater}, torch: {CoreCommands.Ask("torch status")}; {CoreCommands.Ask("hands status")}");
        PlayerTeleportUtil.GotoPosition(back);
        // The core frees stuck hands after 30 s at most.
        yield return Step.WaitUpTo(45f, () => !LocalPlayer.InWater && CoreCommands.Ask("hands free").StartsWith("PASS"));
        yield return Step.WaitUpTo(LightTime * 2, () => Burns);
        if (!wet)
            throw new CommandFailed("the player did not get into deep water");
        if (burned)
            throw new CommandFailed("the torch went on burning in the water");
        CoreCommands.Run("hands free");
        CoreCommands.Run("torch held");
    }

    /// <summary>The hands hang as they did once; the core has to free them.</summary>
    private static IEnumerable<Step> Hang()
    {
        CoreCommands.Run("hands hang");
        yield return Step.Wait(5f);
        if (CoreCommands.Ask("hands free").StartsWith("PASS"))
            throw new CommandFailed("the game freed the hands by itself, nothing was tested");
        yield return Step.WaitUpTo(15f, () => CoreCommands.Ask("hands free").StartsWith("PASS"));
        CoreCommands.Run("hands free");
    }

    private static IEnumerable<Step> Build(string what)
    {
        World.RequireHost();
        var place = Enemies.DryPlace(LocalPlayer.Transform.position, new Vector2(3f, 8f)) ?? throw new CommandFailed("no dry ground around this player");
        return what switch
        {
            "standing" => Stand(place),
            "wall" => Hang(place),
            _ => throw new CommandFailed("torch build standing or torch build wall"),
        };
    }

    /// <summary>A stick with cloth in the ground is no blueprint but a fire with another first piece: put up as the game puts up Kelvin's campfires.</summary>
    private static IEnumerable<Step> Stand(Vector3 place)
    {
        ElementProfile profile = null;
        foreach (var one in Resources.FindObjectsOfTypeAll<ElementProfile>())
        {
            if (one != null && one.name == "StandingFireProfile")
                profile = one;
        }

        if (profile == null || profile.Prefab == null)
            throw new CommandFailed("the game's standing torch was not found");
        var before = CountStanding();
        var fire = new GameObject("Fire").AddComponent<FireStructure>();
        fire.SetInstanceID((uint)FireStructure.Counter.IncrementThenGetValue());
        fire.gameObject.name = $"Fire{fire.InstanceID}";
        fire.transform.SetPositionAndRotation(place, Quaternion.identity);
        RuntimeStructureDatabase.RegisterStructure(fire);
        fire.AddElement(profile.Prefab);
        yield return Step.WaitUpTo(10f, () => CountStanding() > before);
        yield return Step.Wait(2f);
        if (CountStanding() <= before)
            throw new CommandFailed($"the standing torch is not there at {World.Format(place)}");
        ConsoleLog.Info($"a standing torch at {World.Format(place)}");
    }

    private static IEnumerable<Step> Hang(Vector3 place)
    {
        var system = StructureCraftingSystem.TryGetInstance(out var crafting) ? crafting : throw new CommandFailed("the game's building system was not found");
        StructureRecipe chosen = null;
        foreach (var recipe in system._recipeDatabase.Recipes)
        {
            if (recipe != null && recipe.name == "WallTorchRecipe")
                chosen = recipe;
        }

        if (chosen == null)
            throw new CommandFailed("no blueprint for a wall torch");
        var before = Walls().Count;
        system.PlaceStructureNode(chosen, place + Vector3.up * 1.2f, Quaternion.identity, false, default, true, false, null);
        yield return Step.WaitUpTo(20f, () => Walls().Count > before);
        yield return Step.Wait(2f);
        var walls = Walls();
        if (walls.Count <= before)
            throw new CommandFailed($"no wall torch at {World.Format(place)}, near it: {string.Join(", ", Around3(place))}");
        ConsoleLog.Info($"a wall torch at {World.Format(place)}: {walls[^1]}");
    }

    private static int CountStanding()
    {
        var me = LocalPlayer.Transform.position;
        return UnityEngine.Object.FindObjectsOfType<CookingFireNew>().Count(f => Vector3.Distance(f.transform.position, me) < Around && f.GetComponentInParent<StructureElement>() is { } e && e.name.StartsWith("StandingFire"));
    }

    private static List<string> Walls()
    {
        var me = LocalPlayer.Transform.position;
        return UnityEngine.Object.FindObjectsOfType<ScrewStructure>().Where(e => e.name.StartsWith("WallTorchStructure") && !e.name.Contains("Node") && Vector3.Distance(e.transform.position, me) < Around)
            .Select(e => e.name).ToList();
    }

    /// <summary>What the game made instead, for the report.</summary>
    private static IEnumerable<string> Around3(Vector3 place) =>
        Physics.OverlapSphere(place + Vector3.up, 3f).Select(c => c.transform.root.name).Distinct().Take(8);
}
