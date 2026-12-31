using Sons.Crafting;
using Sons.Crafting.Structures;
using Sons.Inventory;
using TheForest.Items.Inventory;
using TheForest.Player.Actions;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ExpandedTestConsole;

/// <summary>Sets up shelves, the crafting mat and blueprints for the tests of crafting from storage. What the mod does with them is asked from the core.</summary>
internal static class Storing
{
    private const float Around = 19f, FarAway = 60f;

    private static Vector3? _back;

    private static PlayerInventory Bag => LocalPlayer.Inventory;

    public static IEnumerable<Step> Run(string[] words)
    {
        World.RequirePlaying();
        if (words.FirstOrDefault() is "craft" && words.Length > 1)
            return Craft(string.Join(' ', words.Skip(1)));
        var item = words.Length > 1 && int.TryParse(words[1], out var id) ? id : 0;
        var number = words.Length > 2 && int.TryParse(words[2], out var n) ? n : 1;
        return words.FirstOrDefault() switch
        {
            "open" => Open(true),
            "close" => Open(false),
            "place" => StoringMore.Place(),
            "shelf" => StoringMore.Shelf(),
            "pot" => StoringMore.Pot(),
            "grill" => StoringMore.Grill(),
            "fire" when item > 0 => StoringMore.OnFire(item, number),
            "cook" => StoringMore.Cook(),
            "cooked" => StoringMore.Cooked(),
            "leave" => StoringMore.Leave(),
            "far" => Far(),
            "back" => Back(),
            "hold" => Hold(words.Length > 1 && World.TryNumber(words[1], out var seconds) && seconds is > 0 and <= 60 ? seconds : 5f),
            "holder" when item > 0 => Holder(item),
            "put" when item > 0 => Put(item, number),
            "mat" when item > 0 => OnMat(item, number),
            "empty" when item > 0 => Empty(item),
            "fill" when item > 0 => Fill(item),
            "plan" when item > 0 => Plan(item, number),
            "built" when item > 0 => Built(item, number),
            _ => throw new CommandFailed("store holder ITEM, put ITEM N, open, close, mat ITEM N, craft NAME, empty ITEM, fill ITEM, plan ITEM N, hold 5, built ITEM N, place, shelf, pot, cook, cooked, grill, fire ITEM N, leave, far, back"),
        };
    }

    private static List<T> Near<T>() where T : MonoBehaviour
    {
        var me = LocalPlayer.Transform.position;
        return UnityEngine.Object.FindObjectsOfType<T>().Where(t => t != null && Vector3.Distance(t.transform.position, me) < Around)
            .OrderBy(t => Vector3.Distance(t.transform.position, me)).ToList();
    }

    private static List<InWorldLayoutItemGroup> Groups(int item) => Near<InWorldLayoutItemGroup>().Where(g => g.ItemId == item && g._storage != null).ToList();

    private static Vector3 Ground() => Enemies.DryPlace(LocalPlayer.Transform.position, new Vector2(5f, 12f)) ?? throw new CommandFailed("no dry ground around this player");

    private static StructureCraftingSystem Building() =>
        StructureCraftingSystem.TryGetInstance(out var system) ? system : throw new CommandFailed("the game's building system was not found");

    private static List<StructureRecipe> Recipes(StructureCraftingSystem system)
    {
        var recipes = new List<StructureRecipe>();
        foreach (var recipe in system._recipeDatabase.Recipes)
        {
            if (recipe != null && !recipe.IsTreeStructure && !recipe.UseFreeFormStructure)
                recipes.Add(recipe);
        }

        return recipes;
    }

    /// <summary>Looking through the whole scene takes long, so not every frame.</summary>
    private static Func<bool> NowAndThen(Func<bool> check)
    {
        var next = 0f;
        return () =>
        {
            if (Time.realtimeSinceStartup < next)
                return false;
            next = Time.realtimeSinceStartup + 0.5f;
            return check();
        };
    }

    // ---- shelves ----

    private static IEnumerable<Step> Holder(int item)
    {
        World.RequireHost();
        var system = Building();
        var chosen = Recipes(system).FirstOrDefault(r => r.CompletedStructurePrefab != null && r.CompletedStructurePrefab.GetComponentsInChildren<InWorldLayoutItemGroup>(true).Any(g => g.ItemId == item && !g._blockAddItemInteraction))
                     ?? throw new CommandFailed($"no blueprint holds item {item}");
        var before = Groups(item).Count;
        system.PlaceStructureNode(chosen, Ground(), Quaternion.identity, false, default, true, false, null);
        yield return Step.Until($"the holder {chosen.name}", 20f, NowAndThen(() => Groups(item).Count > before));
        yield return Step.Wait(2f);
        ConsoleLog.Info($"holder {chosen.name}, up to {Groups(item)[0].MaxAmount} in it");
    }

    private static IEnumerable<Step> Put(int item, int count)
    {
        World.RequireHost();
        var group = Groups(item).FirstOrDefault() ?? throw new CommandFailed("no shelf for it near");
        var before = group.GetCurrentCount();
        group.Storage.ItemInstanceManager.TryAddItems(item, count, false);
        group.RefreshItems(item);
        yield return Step.Until($"{before + count} in the shelf, there were {before}", 5f, () => group.GetCurrentCount() == before + count);
        ConsoleLog.Info($"{before} -> {group.GetCurrentCount()} of item {item} in the shelf");
    }

    // ---- bag and mat ----

    private static IEnumerable<Step> Open(bool open)
    {
        if (open && !LocalPlayer.IsInInventory)
            Bag.Open();
        else if (!open && LocalPlayer.IsInInventory)
            Bag.Close(false);
        yield return Step.Until(open ? "the inventory to open" : "the inventory to close", 8f, () => LocalPlayer.IsInInventory == open);
        yield return Step.Wait(2f);
    }

    /// <summary>What a click on it in the inventory does.</summary>
    private static IEnumerable<Step> OnMat(int item, int count)
    {
        var mat = CraftingSystem.Instance;
        if (!LocalPlayer.IsInInventory || mat == null)
            throw new CommandFailed("the inventory is closed");
        for (var i = 0; i < count; i++)
        {
            var had = World.Amount(item);
            if (had == 0 || !mat.CanHoldMoreOfIngredient(item))
                throw new CommandFailed($"{had} of item {item} in the bag, {mat.GetIngredientCount(item)} on the mat");
            Bag.RemoveItem(item, 1, false, false, false, null, false);
            mat.AddIngredient(new ItemInstance(item));
            yield return Step.Wait(0.3f);
        }

        ConsoleLog.Info($"{mat.GetIngredientCount(item)} of item {item} on the mat");
    }

    /// <summary>What a click on the cog does.</summary>
    private static IEnumerable<Step> Craft(string name)
    {
        var item = World.FindItem(name);
        var before = World.Amount(item._id);
        if (!CraftingSystem.Instance.TryCombineIngredients())
            throw new CommandFailed("what lies on the mat makes nothing");
        yield return Step.Wait(8f);
        CraftingSystem.Instance.StashAllCraftingResultItems();
        yield return Step.Until($"{item.Name} in the bag", 5f, () => World.Amount(item._id) > before);
        ConsoleLog.Info($"{item.Name}: {before} -> {World.Amount(item._id)}");
    }

    private static IEnumerable<Step> Empty(int item)
    {
        if (World.Amount(item) is var count and > 0)
            Bag.RemoveItem(item, count, false, false, false, null, false);
        yield return Step.Until($"no item {item} in the bag", 5f, () => World.Amount(item) == 0);
    }

    private static IEnumerable<Step> Fill(int item)
    {
        var most = Bag.GetMaxAmountOf(item);
        if (most <= 0)
            throw new CommandFailed($"item {item} has no limit");
        if (most > World.Amount(item))
            Bag.AddItem(item, most - World.Amount(item), true, false, null);
        yield return Step.Until($"{most} of item {item} in the bag", 5f, () => World.Amount(item) >= most);
        ConsoleLog.Info($"{World.Amount(item)} of item {item} in the bag, the most is {most}");
    }

    // ---- blueprints ----

    private static StructureCraftingNode Node(int item) => Near<StructureCraftingNode>().FirstOrDefault(n => n.TryGetRemainingAmountOfItem(item, out var left) && left > 0)
                                                           ?? throw new CommandFailed($"no blueprint near wants item {item}");

    private static IEnumerable<Step> Plan(int item, int least)
    {
        World.RequireHost();
        var system = Building();
        var chosen = Recipes(system).Where(r => r.RequiredCount(item) >= least).OrderBy(r => r.Ingredients.Count).ThenBy(r => r.RequiredCount(item)).FirstOrDefault()
                     ?? throw new CommandFailed($"no blueprint wants {least} of item {item}");
        var before = Near<StructureCraftingNode>().Count;
        system.PlaceStructureNode(chosen, Ground(), Quaternion.identity, false, default, false, false, null);
        yield return Step.Until($"the blueprint {chosen.name}", 15f, NowAndThen(() => Near<StructureCraftingNode>().Count > before));
        ConsoleLog.Info($"blueprint {chosen.name}, wants {chosen.RequiredCount(item)} of item {item}, first item {Near<StructureCraftingNode>()[0].GetNextRequiredIngredientId()}");
    }

    /// <summary>The build key held down while the player looks at the nearest blueprint, through the game's own function.</summary>
    private static IEnumerable<Step> Hold(float seconds)
    {
        var node = Near<StructureCraftingNode>().FirstOrDefault() ?? throw new CommandFailed("no blueprint near");
        var action = UnityEngine.Object.FindObjectOfType<PlayerStructureCraftingAction>() ?? throw new CommandFailed("the game's building action was not found");
        var system = Building();
        yield return Step.WaitUpTo(seconds, () =>
        {
            if (node == null)
                return true; // Finished.
            system.SetActiveStructureNode(node);
            action.OnAddIngredientToStructureAction(new InputAction.CallbackContext());
            return false;
        });
        system.SetActiveStructureNode(null);
        ConsoleLog.Info(node == null ? "the blueprint is finished" : $"{node.CountAddedIngredients()} pieces in the blueprint, next item {node.GetNextRequiredIngredientId()}");
    }

    private static IEnumerable<Step> Built(int item, int count)
    {
        var node = Node(item);
        yield return Step.WaitUpTo(5f, () => node.CountAddedIngredients() == count);
        if (node.CountAddedIngredients() != count)
            throw new CommandFailed($"{node.CountAddedIngredients()} pieces in the blueprint, not {count}");
        ConsoleLog.Info($"{count} pieces in the blueprint");
    }

    // ---- places ----

    private static IEnumerable<Step> Far()
    {
        var here = LocalPlayer.Transform.position;
        var there = Enemies.DryPlace(here, new Vector2(FarAway, FarAway + 40f)) ?? throw new CommandFailed("no dry ground further away");
        _back = here;
        PlayerTeleportUtil.GotoPosition(there);
        yield return Step.Wait(4f);
        ConsoleLog.Info($"{Vector3.Distance(here, LocalPlayer.Transform.position):0} m away");
    }

    private static IEnumerable<Step> Back()
    {
        PlayerTeleportUtil.GotoPosition(_back ?? throw new CommandFailed("first: store far"));
        yield return Step.Wait(4f);
    }
}
