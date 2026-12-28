using Construction;
using Sons.Crafting.Structures;
using Sons.Gameplay;
using Sons.Gameplay.Cooking;
using Sons.Gameplay.GrabBag;
using Sons.Inventory;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Free building with what is in the hand, and the pot on the fire, for the tests of taking things from storage.</summary>
internal static class StoringMore
{
    private const float Around = 19f;
    private const int PotId = 517, FoodBagId = 351;
    private const int Looks = 24;

    private static CookingSurface _fire;
    private static GrabBagController _bag;
    private static int _second;

    private static ItemInstanceManager InBag => LocalPlayer.Inventory._itemInstanceManager;

    private static List<T> Near<T>() where T : MonoBehaviour
    {
        var me = LocalPlayer.Transform.position;
        return UnityEngine.Object.FindObjectsOfType<T>().Where(t => t != null && Vector3.Distance(t.transform.position, me) < Around)
            .OrderBy(t => Vector3.Distance(t.transform.position, me)).ToList();
    }

    private static int Built() =>
        int.TryParse(CoreCommands.Ask("storage pieces 0").Split(' ').FirstOrDefault(w => int.TryParse(w, out _)), out var pieces) ? pieces : 0;

    /// <summary>Looks at the ground until the game shows where the piece would go, then does what the game does for the button.</summary>
    public static IEnumerable<Step> Place()
    {
        var manager = UnityEngine.Object.FindObjectOfType<ConstructionManager>() ?? throw new CommandFailed("the game's free building was not found");
        var before = Built();
        var me = LocalPlayer.Transform;
        var looks = 0;
        IConstructionModule module = null;
        // Not every place will do: a tree, a slope or a stone may be in the way.
        while (module == null && looks < Looks)
        {
            var way = Quaternion.Euler(0f, looks % 8 * 45f, 0f) * me.forward * (2f + looks / 8 * 0.8f);
            looks++;
            yield return Step.WaitUpTo(1f, () =>
            {
                World.LookAt(me.position + way);
                return (module = manager._staged?.Module) != null;
            });
        }

        if (module == null)
        {
            var (player, target) = (manager.Player, manager.CurrentTarget);
            throw new CommandFailed($"the game offers no place for what is in the hand after {looks} looks: holds {manager.HeldItem?.Name ?? "nothing"}, allowed {player?.AllowConstructions}, busy {player?.IsInMidAction}, " +
                                    $"moves {player?.IsMoving}, enemies {player?.IsFacingEnemies}, cave {player?.IsInCave}, on terrain {manager.CanPlaceOnTerrain}, aims at {(target == null ? "nothing" : $"{target.Transform?.name} {target.HitDistance:0.0} m, ground {target.IsTerrain}")}");
        }

        ConsoleLog.Info($"places by \"{module.Name}\" at look {looks}");
        manager.ActivateModule(module);
        yield return Step.Until("the piece to be built in", 12f, () => Built() > before);
        yield return Step.Until("the hands to be free", 10f, () => !LocalPlayer.IsInMidAction);
    }

    /// <summary>A finished shelf for all kinds of things.</summary>
    public static IEnumerable<Step> Shelf()
    {
        World.RequireHost();
        var system = StructureCraftingSystem.TryGetInstance(out var found) ? found : throw new CommandFailed("the game's building system was not found");
        StructureRecipe chosen = null;
        foreach (var recipe in system._recipeDatabase.Recipes)
        {
            if (recipe != null && !recipe.IsTreeStructure && !recipe.UseFreeFormStructure && recipe.CompletedStructurePrefab != null
                && recipe.CompletedStructurePrefab.GetComponentInChildren<ItemStorageController>(true) != null)
            {
                chosen = recipe;
                break;
            }
        }

        if (chosen == null)
            throw new CommandFailed("no blueprint is such a shelf");
        var before = Near<ItemStorageController>().Count;
        var ground = Enemies.DryPlace(LocalPlayer.Transform.position, new Vector2(5f, 12f)) ?? throw new CommandFailed("no dry ground around this player");
        system.PlaceStructureNode(chosen, ground, Quaternion.identity, false, default, true, false, null);
        yield return Step.Until($"the shelf {chosen.name}", 20f, () => Near<ItemStorageController>().Count > before);
        yield return Step.Wait(2f);
        ConsoleLog.Info($"shelf {chosen.name}");
    }

    /// <summary>A pot with water on the nearest fire, and the food bag open there as after the player has opened it.</summary>
    public static IEnumerable<Step> Pot()
    {
        World.RequireHost();
        _fire = Near<CookingSurface>().FirstOrDefault() ?? throw new CommandFailed("no fire near");
        if (!_fire.HasCookingPot)
            _fire.TryAddItem(new ItemInstance(PotId));
        yield return Step.Until("the pot on the fire", 5f, () => _fire.HasCookingPot && _fire._cookingPot != null && _fire._cookingPot.IsActive);
        var pot = _fire._cookingPot;
        if (!pot.HasWater)
            pot._liquidVolume.Refill(Recipes().GetCleanWaterRecipe());
        yield return Step.Until("water in the pot", 5f, () => pot.HasWater);
        if (World.Amount(FoodBagId) == 0)
            LocalPlayer.Inventory.AddItem(FoodBagId, 1, true, false, null);
        World.LookAt(_fire.transform.position);
        yield return Step.Wait(0.5f);
        // As the player's button at a fire: the game takes the food bag in the hand, which opens it for this fire.
        var fire = _fire.GetComponentInParent<CookingFireNew>() ?? throw new CommandFailed("this fire is not one of the game's own");
        fire.GrabEnter();
        fire.OnInteractWithFire(new UnityEngine.InputSystem.InputAction.CallbackContext());
        yield return Step.Until("the food bag to open", 10f, () =>
        {
            _bag = UnityEngine.Object.FindObjectOfType<GrabBagController>();
            return _bag != null && LocalPlayer.CurrentView == PlayerInventory.PlayerViews.GrabBag;
        });
        yield return Step.Wait(1f);
        if (_bag._cookingSurface == null)
            throw new CommandFailed("the food bag is open, but not for the fire");
    }

    private static CookingRecipeDatabase Recipes() =>
        Resources.FindObjectsOfTypeAll<CookingRecipeDatabase>().FirstOrDefault(d => d != null) ?? throw new CommandFailed("the list of recipes was not found");

    /// <summary>The first thing of a recipe goes into the pot, the second one onto the shelf, as fresh as the player had it in the bag.</summary>
    public static IEnumerable<Step> Cook()
    {
        var pot = _fire != null ? _fire._cookingPot : throw new CommandFailed("first: store pot");
        var shelf = Near<ItemStorageController>().FirstOrDefault() ?? throw new CommandFailed("first: store shelf");
        foreach (var recipe in Recipes()._recipes)
        {
            if (recipe == null || recipe.Ingredients == null || recipe.Ingredients.Count != 2)
                continue;
            var (first, second) = (recipe.Ingredients[0], recipe.Ingredients[1]);
            if (first.ItemId == second.ItemId || !shelf.TryGetAvailableHook(new ItemInstance(second.ItemId), second.ItemId, out var hook) || hook == null)
                continue;
            for (var i = 0; i < first.Count; i++)
                pot.AddItem(new ItemInstance(first.ItemId));
            _second = second.ItemId;
            // None of it may be in the bag, or it would be taken from there.
            if (World.Amount(_second) is var had and > 0)
                LocalPlayer.Inventory.RemoveItem(_second, had, false, false, false, null, false);
            LocalPlayer.Inventory.AddItem(_second, second.Count, true, false, null);
            yield return Step.Wait(1f);
            var special = 0;
            for (var i = 0; i < second.Count; i++)
            {
                ItemInstance instance = null;
                foreach (var one in InBag.GetAllItemsOfType(_second))
                    instance = one ?? instance;
                if (instance != null && InBag.TryRemoveItem(instance))
                    special++;
                else
                    LocalPlayer.Inventory.RemoveItem(_second, 1, false, false, false, null, false);
                hook.Storage.ItemInstanceManager.TryAddItem(instance ?? new ItemInstance(_second), false);
            }

            hook.Storage.OnStorageContentsChanged?.Invoke(_second);
            yield return Step.Wait(1f);
            var there = hook.Storage.ItemInstanceManager.GetItemCount(_second);
            if (there != second.Count || World.Amount(_second) != 0)
                throw new CommandFailed($"{there} of {second.Count} on the shelf, {World.Amount(_second)} in the bag");
            ConsoleLog.Info($"{recipe.Name}: {first.Count} x {first.ItemId} in the pot, {second.Count} x {_second} on the shelf, {special} of them with their own freshness");
            yield break;
        }

        throw new CommandFailed("no recipe of two things fits this shelf");
    }

    /// <summary>The second thing lies in the pot too: what the cog does then.</summary>
    public static IEnumerable<Step> Cooked()
    {
        var pot = _fire != null ? _fire._cookingPot : throw new CommandFailed("first: store pot");
        var there = 0;
        foreach (var thing in pot._ingredients)
            there += thing.ItemId == _second ? thing.Count : 0;
        if (there == 0)
            throw new CommandFailed($"no item {_second} in the pot");
        ConsoleLog.Info($"{there} of item {_second} in the pot, {World.Amount(_second)} in the bag, storage: {CoreCommands.Ask($"storage food {_second} 0")}");
        pot.BeginCooking();
        yield return Step.Until("the pot to cook", 5f, () => pot.IsCooking || pot.IsCooked);
    }

    public static IEnumerable<Step> Leave()
    {
        if (_fire == null)
            throw new CommandFailed("first: store pot");
        if (_bag != null)
            _bag.PutAway();
        yield return Step.WaitUpTo(5f, () => LocalPlayer.CurrentView == PlayerInventory.PlayerViews.World);
        yield return Step.Wait(1f);
    }
}
