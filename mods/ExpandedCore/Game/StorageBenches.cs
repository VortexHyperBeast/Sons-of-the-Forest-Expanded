using HarmonyLib;
using Sons.Crafting;
using Sons.Gameplay.Cooking;
using Sons.Inventory;
using TheForest.Utils;

namespace ExpandedCore;

/// <summary>A place where things are put together by a recipe: the crafting mat or the cooking pot.</summary>
internal interface IBench
{
    /// <summary>Food counts too that is raw or a little old.</summary>
    bool Food { get; }

    /// <summary>What lies in it already, by item.</summary>
    Dictionary<int, int> Lying();

    /// <summary>What can still become of it.</summary>
    List<BenchRecipe> Recipes();

    int InBag(int item);
    bool May(int item);

    /// <summary>From the bag into it.</summary>
    void Lay(StorageRules.Offer offer);
}

internal sealed record BenchRecipe(IReadOnlyList<Things> Needs, string Name, IntPtr Key);

internal sealed class MatBench : IBench
{
    private static CraftingSystem Mat => CraftingSystem.Instance is { } system && system != null && system.isActiveAndEnabled ? system : null;

    public static MatBench Open => LocalPlayer.IsInInventory && Mat != null ? new MatBench() : null;

    public bool Food => false;

    public Dictionary<int, int> Lying()
    {
        var lying = new Dictionary<int, int>();
        foreach (var thing in Mat.CurrentIngredients)
            lying[thing.ItemId] = lying.GetValueOrDefault(thing.ItemId) + thing.Count;
        return lying;
    }

    public List<BenchRecipe> Recipes()
    {
        var recipes = new List<BenchRecipe>();
        foreach (var recipe in Mat._availableRecipes)
        {
            if (recipe == null || recipe.RecipeType is not (CraftingRecipe.Type.CraftNewItem or CraftingRecipe.Type.ApplyWeaponMod))
                continue;
            var needs = new List<Things>();
            foreach (var ingredient in recipe.Ingredients)
                needs.Add(new Things(ingredient.ItemId, ingredient.Count));
            recipes.Add(new BenchRecipe(needs, NameOf(recipe), recipe.Pointer));
        }

        return recipes;
    }

    public int InBag(int item) => CartItems.PlainInBag(item);

    /// <summary>Weapons are laid on the mat by the player, who knows which one is meant.</summary>
    public bool May(int item) => CartItems.Find(item) != null && !CartItems.InArms(item) && !CartItems.IsTool(item);

    private static string NameOf(CraftingRecipe recipe)
    {
        foreach (var result in recipe._resultingItems)
        {
            if (result != null && CartItems.Find(result.Id) != null)
                return CartItems.NameOf(result.Id);
        }

        return recipe.name;
    }

    /// <summary>As when the player clicks on it there.</summary>
    public void Lay(StorageRules.Offer offer)
    {
        foreach (var (item, count) in offer.ToMat)
        {
            for (var i = 0; i < count; i++)
            {
                var had = CartItems.PlainInBag(item);
                if (Mat is not { } mat || had <= 0 || !mat.CanHoldMoreOfIngredient(item))
                    break;
                LocalPlayer.Inventory.RemoveItem(item, 1, false, false, false, null, false);
                // Only what has really left the bag may lie on the mat.
                if (CartItems.PlainInBag(item) >= had)
                    break;
                mat.AddIngredient(new ItemInstance(item));
            }
        }
    }

    public static int CountOf(int item) => Mat?.GetIngredientCount(item) ?? 0;
}

/// <summary>The pot on a fire, while the player has the food bag open there. The pot's own list decides what can be cooked, with or without water.</summary>
internal sealed class PotBench : IBench
{
    private static CookingSurface _fire;

    private readonly CookingPot _pot;

    private PotBench(CookingPot pot) => _pot = pot;

    public static PotBench Open => PotOf(_fire) is { } pot ? new PotBench(pot) : null;

    public static bool IsAtFire => _fire != null;

    private static CookingPot PotOf(CookingSurface fire) =>
        fire != null && fire._cookingPot is { IsActive: true, IsCooking: false, IsCooked: false } pot && pot.GetIsValid() ? pot : null;

    public static void Reset() => _fire = null;

    public bool Food => true;

    public Dictionary<int, int> Lying()
    {
        var lying = new Dictionary<int, int>();
        foreach (var thing in _pot._ingredients)
            lying[thing.ItemId] = lying.GetValueOrDefault(thing.ItemId) + thing.Count;
        return lying;
    }

    public List<BenchRecipe> Recipes()
    {
        var recipes = new List<BenchRecipe>();
        foreach (var recipe in _pot._availableRecipes)
        {
            if (recipe == null || recipe.RequiresWater && !_pot.HasWater)
                continue;
            var needs = new List<Things>();
            foreach (var ingredient in recipe.Ingredients)
                needs.Add(new Things(ingredient.ItemId, ingredient.Count));
            recipes.Add(new BenchRecipe(needs, recipe.Name, recipe.Pointer));
        }

        return recipes;
    }

    public int InBag(int item) => CartItems.CountOf(item);

    /// <summary>A recipe for the pot asks for nothing but food.</summary>
    public bool May(int item) => CartItems.Find(item) != null && !CartItems.InArms(item);

    public void Lay(StorageRules.Offer offer)
    {
        foreach (var (item, count) in offer.ToMat)
        {
            for (var i = 0; i < count; i++)
            {
                if (!CartItems.TakeOne(item))
                    break;
                _pot.AddItem(new ItemInstance(item));
            }
        }
    }

    /// <summary>For tests: as if the player had opened the food bag at this fire.</summary>
    internal static void OpenAt(CookingSurface fire) => _fire = fire;

    internal static CookingSurface Fire => _fire;

    [HarmonyPatch(typeof(CookingSurface), nameof(CookingSurface.OpenInteractionReceiver))]
    internal static class OpenPatch
    {
        private static void Postfix(CookingSurface __instance) => _fire = __instance;
    }

    [HarmonyPatch(typeof(CookingSurface), nameof(CookingSurface.CloseInteractionReceiver))]
    internal static class ClosePatch
    {
        private static void Prefix() => _fire = null;
    }
}
