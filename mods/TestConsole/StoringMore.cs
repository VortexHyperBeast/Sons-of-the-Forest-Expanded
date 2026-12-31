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
    private const int Looks = 24, Places = 3, ShelvesToTry = 6;

    private static CookingSurface _fire;
    private static ItemStorageController _shelf;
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

    /// <summary>
    /// Looks at the ground until the game shows where the piece would go, then does what the game does for the button.
    /// A place that comes to nothing (the game checks it again after the animation) is left, and the next one tried.
    /// </summary>
    public static IEnumerable<Step> Place()
    {
        var manager = UnityEngine.Object.FindObjectOfType<ConstructionManager>() ?? throw new CommandFailed("the game's free building was not found");
        var before = Built();
        var me = LocalPlayer.Transform;
        var (looks, tried, seen) = (0, new List<string>(), new HashSet<string>());
        while (looks < Looks && tried.Count < Places && Built() == before)
        {
            IConstructionModule module = null;
            // Not every place will do: a tree, a slope or a stone may be in the way.
            while (module == null && looks < Looks)
            {
                var way = Quaternion.Euler(0f, looks % 8 * 45f, 0f) * me.forward * (2f + looks / 8 * 0.8f);
                looks++;
                yield return Step.WaitUpTo(1f, () =>
                {
                    World.LookAt(me.position + way);
                    var staged = manager._staged?.Module;
                    if (staged == null)
                        return false;
                    seen.Add(staged.Name);
                    // Cutting and moving something take nothing from the player.
                    if (staged.ConsumesProfileItem)
                        module = staged;
                    return module != null;
                });
            }

            if (module == null)
                break;
            tried.Add($"{module.Name} at look {looks}");
            ConsoleLog.Info($"places by \"{module.Name}\" at look {looks}");
            // The button only sets this, and the game starts the animation for it. Without it the game waits for the button for ever.
            var plain = module.TryCast<ConstructionModule>() ?? throw new CommandFailed($"{module.Name} is no plain module");
            plain._IsPerformingAnimation_k__BackingField = true;
            manager.ActivateModule(module);
            yield return Step.WaitUpTo(12f, () => Built() > before);
            if (Built() > before)
                break;
            ConsoleLog.Info($"nothing was built in: animation {plain._IsPerformingAnimation_k__BackingField}, busy {LocalPlayer.IsInMidAction}, holds {manager.HeldItem?.Name ?? "nothing"}");
            manager.ResetAll();
            yield return Step.Wait(1f);
        }

        if (Built() == before)
        {
            var (player, target) = (manager.Player, manager.CurrentTarget);
            throw new CommandFailed($"{(tried.Count == 0 ? "the game offers no place" : $"nothing was built in by {string.Join(", ", tried)}")} after {looks} looks: offered {(seen.Count == 0 ? "nothing" : string.Join(", ", seen))}, holds {manager.HeldItem?.Name ?? "nothing"}, allowed {player?.AllowConstructions}, busy {player?.IsInMidAction}, " +
                                    $"moves {player?.IsMoving}, enemies {player?.IsFacingEnemies}, cave {player?.IsInCave}, on terrain {manager.CanPlaceOnTerrain}, aims at {(target == null ? "nothing" : $"{target.Transform?.name} {target.HitDistance:0.0} m, ground {target.IsTerrain}")}");
        }

        yield return Step.Until("the hands to be free", 10f, () => !LocalPlayer.IsInMidAction);
    }

    /// <summary>A finished shelf that takes the last thing of a recipe for the pot. Racks for heads, weapons and arrows are such things for the game too.</summary>
    public static IEnumerable<Step> Shelf()
    {
        World.RequireHost();
        var system = StructureCraftingSystem.TryGetInstance(out var found) ? found : throw new CommandFailed("the game's building system was not found");
        var shelves = new List<StructureRecipe>();
        foreach (var recipe in system._recipeDatabase.Recipes)
        {
            if (recipe != null && !recipe.IsTreeStructure && !recipe.UseFreeFormStructure && recipe.CompletedStructurePrefab != null
                && recipe.CompletedStructurePrefab.GetComponentInChildren<ItemStorageController>(true) != null)
                shelves.Add(recipe);
        }

        if (shelves.Count == 0)
            throw new CommandFailed("no blueprint is such a shelf");
        _shelf = null;
        foreach (var chosen in shelves.OrderBy(r => r.name.Contains("Shelf") ? 0 : r.name.Contains("Trophy") ? 2 : 1).Take(ShelvesToTry))
        {
            var before = Near<ItemStorageController>().Select(s => s.Pointer).ToHashSet();
            var ground = Enemies.DryPlace(LocalPlayer.Transform.position, new Vector2(5f, 12f)) ?? throw new CommandFailed("no dry ground around this player");
            ItemStorageController built = null;
            system.PlaceStructureNode(chosen, ground, Quaternion.identity, false, default, true, false, null);
            yield return Step.Until($"the shelf {chosen.name}", 20f, () => (built = Near<ItemStorageController>().FirstOrDefault(s => !before.Contains(s.Pointer))) != null);
            yield return Step.Wait(2f);
            var dish = Dish(built);
            ConsoleLog.Info($"shelf {chosen.name}: {(dish == null ? "takes nothing for the pot" : $"takes item {dish.Value.Last.ItemId} for {dish.Value.Recipe.Name}")}");
            if (dish == null)
                continue;
            _shelf = built;
            yield break;
        }

        throw new CommandFailed($"none of {string.Join(", ", shelves.Select(s => s.name))} takes something for the pot (the first {ShelvesToTry} tried)");
    }

    /// <summary>A recipe for the pot whose last thing this shelf takes: the fewest things first.</summary>
    private static (CookingRecipe Recipe, List<(int ItemId, int Count)> Others, (int ItemId, int Count) Last)? Dish(ItemStorageController shelf)
    {
        var dishes = new List<(CookingRecipe, List<(int ItemId, int Count)>, (int ItemId, int Count))>();
        foreach (var recipe in Recipes()._recipes)
        {
            if (recipe == null || recipe.Ingredients == null || !recipe._requiresCookingPot || recipe.Ingredients.Count < 2)
                continue;
            var things = new List<(int ItemId, int Count)>();
            foreach (var thing in recipe.Ingredients)
                things.Add((thing.ItemId, thing.Count));
            if (things.Any(t => t.ItemId <= 0) || things.Select(t => t.ItemId).Distinct().Count() < things.Count)
                continue;
            foreach (var last in things)
            {
                if (shelf.TryGetAvailableHook(new ItemInstance(last.ItemId), last.ItemId, out var hook) && hook != null)
                    dishes.Add((recipe, things.Where(t => t.ItemId != last.ItemId).ToList(), last));
            }
        }

        return dishes.Count == 0 ? null : dishes.OrderBy(d => d.Item2.Count).ThenBy(d => d.Item3.Count).First();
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
        foreach (var step in OpenBag())
            yield return step;
    }

    /// <summary>The food bag open at the nearest fire, which must have no pot.</summary>
    public static IEnumerable<Step> Grill()
    {
        _fire = Near<CookingSurface>().FirstOrDefault(f => !f.HasCookingPot) ?? throw new CommandFailed("no fire without a pot near");
        foreach (var step in OpenBag())
            yield return step;
    }

    /// <summary>How many of this item lie on the fire. A guest does not know what lies there, only that a place is taken.</summary>
    public static IEnumerable<Step> OnFire(int item, int number)
    {
        var fire = _fire != null ? _fire : throw new CommandFailed("first: store grill");
        int Lying()
        {
            var lying = 0;
            foreach (var place in fire._cookingSurfaceHookPoints)
            {
                if (place != null && !place.IsAvailable() && (BoltNetwork.isClient || place.GetItemInstance()?._itemID == item))
                    lying++;
            }

            return lying;
        }

        yield return Step.WaitUpTo(5f, () => Lying() == number);
        if (Lying() != number)
            throw new CommandFailed($"{Lying()} of item {item} on the fire, not {number}");
        ConsoleLog.Info($"{number} of item {item} on the fire");
    }

    private static IEnumerable<Step> OpenBag()
    {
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

    /// <summary>All but one thing of a recipe go into the pot, the last one onto the shelf, as fresh as the player had it in the bag.</summary>
    public static IEnumerable<Step> Cook()
    {
        var pot = _fire != null ? _fire._cookingPot : throw new CommandFailed("first: store pot");
        var shelf = _shelf != null ? _shelf : throw new CommandFailed("first: store shelf");
        var (recipe, others, last) = Dish(shelf) ?? throw new CommandFailed("no recipe fits this shelf any more");
        _second = last.ItemId;
        shelf.TryGetAvailableHook(new ItemInstance(_second), _second, out var hook);
        foreach (var thing in others)
        {
            for (var i = 0; i < thing.Count; i++)
                pot.AddItem(new ItemInstance(thing.ItemId));
        }

        // None of it may be in the bag, or it would be taken from there.
        if (World.Amount(_second) is var had and > 0)
            LocalPlayer.Inventory.RemoveItem(_second, had, false, false, false, null, false);
        LocalPlayer.Inventory.AddItem(_second, last.Count, true, false, null);
        yield return Step.Wait(1f);
        var special = 0;
        for (var i = 0; i < last.Count; i++)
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
        if (there != last.Count || World.Amount(_second) != 0)
            throw new CommandFailed($"{there} of {last.Count} on the shelf, {World.Amount(_second)} in the bag");
        ConsoleLog.Info($"{recipe.Name}: {string.Join(", ", others.Select(o => $"{o.Count} x {o.ItemId}"))} in the pot, {last.Count} x {_second} on the shelf, {special} of them with their own freshness");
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
            throw new CommandFailed("first: store pot or grill");
        if (_bag != null)
            _bag.PutAway();
        yield return Step.WaitUpTo(5f, () => LocalPlayer.CurrentView == PlayerInventory.PlayerViews.World);
        yield return Step.Wait(1f);
    }
}
