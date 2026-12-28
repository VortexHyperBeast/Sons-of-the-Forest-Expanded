using Bolt;
using Construction;
using Sons.Crafting.Structures;
using Sons.Gameplay;
using Sons.Weapon;
using SonsSdk;
using SonsSdk.Building;
using SonsSdk.Networking;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// The cargo cart in the blueprint book: the game's own log sled, with two crates to build on it. What stands there in the end is
/// a normal log sled for the game, so a world stays whole when somebody plays it without this mod.
/// </summary>
internal static class CartBlueprint
{
    public const int LogId = 78;
    public const int PlankId = 395;
    private const int StickId = 392;

    /// <summary>Written into the world for carts that are not finished: never change them.</summary>
    private const int RecipeId = 78141;
    private const int BoltId = 78140;

    private static Transform _holder;
    private const int MostTries = 4;
    private static int _failed;

    public static StructureRecipe Recipe { get; private set; }

    /// <summary>The game's own log sled.</summary>
    public static StructureRecipe Sled { get; private set; }

    /// <summary>While a world loads, on every PC: the game makes a new list of blueprints for each one.</summary>
    public static void AddToGame()
    {
        if (_failed >= MostTries)
            return;
        try
        {
            if (Recipe == null)
                Make();
            CustomBlueprintManager.AddRecipeToDatabase(Recipe);
        }
        catch (Exception e)
        {
            _failed++;
            CoreLog.Fail($"carts: no blueprint for the cargo cart: {e}");
        }
    }

    public static string Describe() => Recipe == null ? "no blueprint" : $"blueprint {(ConstructionTools.GetRecipe(RecipeId) != null ? "known to the game" : "MISSING in the game")}, needs {Needs()}";

    private static string Needs()
    {
        var text = new List<string>();
        foreach (var part in Recipe._ingredients)
            text.Add($"{part.Count} {CartItems.NameOf(part.ItemId)}");
        return string.Join(", ", text);
    }

    private static void Make()
    {
        Sled = FindSled() ?? throw new InvalidOperationException("the game has no log sled");
        if (_holder == null)
        {
            // Off, so that nothing in it runs, while the prefab itself is on and works when the game copies it.
            var holder = new GameObject("Expanded blueprints");
            holder.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(holder);
            _holder = holder.transform;
        }

        var built = Sled.CompletedStructurePrefab;
        var prefab = UnityEngine.Object.Instantiate(Sled._structureNodePrefab, _holder, false);
        prefab.name = "ExpandedCargoCartNode";
        var node = prefab.GetComponent<StructureCraftingNode>();
        var pieces = AddCrates(prefab.transform, CartLooks.OnSled(built.transform, built.GetComponentInChildren<LogSledController>(true)));
        AskFor(node, pieces);

        var recipe = UnityEngine.Object.Instantiate(Sled);
        recipe.name = "ExpandedCargoCart";
        recipe.hideFlags = HideFlags.HideAndDontSave;
        recipe._id = RecipeId;
        recipe._boltPrefabId = BoltId;
        recipe._displayName = "Cargo cart";
        recipe._structureNodePrefab = prefab;
        recipe._isDiscovered = true;
        recipe._isDiscoveredInCreative = true;
        node._recipe = recipe;
        CustomBlueprintManager.SetupRecipeIngredients(recipe);

        var entity = prefab.GetComponent<BoltEntity>();
        entity._prefabId = BoltId;
        EntityManager.RegisterPrefab(entity);

        CustomBlueprintManager.CreateBookPage(recipe, null, Page());
        Recipe = recipe;
        CoreLog.Pass($"carts: the cargo cart is in the blueprint book, page made from \"{Sled.name}\"");
    }

    private static StructureRecipe FindSled()
    {
        if (!StructureCraftingSystem.TryGetInstance(out var system))
            throw new InvalidOperationException("the list of blueprints is not there yet");
        foreach (var recipe in system._recipeDatabase._recipes)
        {
            if (recipe == null || recipe._structureNodePrefab == null)
                continue;
            var built = recipe.CompletedStructurePrefab;
            if (built != null && built.GetComponentInChildren<LogSledController>(true) != null)
                return recipe;
        }

        return null;
    }

    private static Il2CppSystem.Collections.Generic.List<StructureCraftingNodeIngredient> AddCrates(Transform node, CartLooks.Layout place)
    {
        var pieces = new Il2CppSystem.Collections.Generic.List<StructureCraftingNodeIngredient>();
        var steps = CrateShape.Build(place.Size.x, place.Size.y, place.Size.z);
        foreach (var crate in place.Crates)
        {
            for (var step = 0; step < steps.Count; step++)
            {
                var piece = new GameObject($"crate {step}") { layer = node.gameObject.layer };
                piece.transform.SetParent(node, false);
                piece.transform.localPosition = crate;
                piece.AddComponent<MeshFilter>().sharedMesh = CartLooks.MeshOf(steps[step], $"Expanded crate {step}");
                piece.AddComponent<MeshRenderer>().sharedMaterial = CartLooks.Wood;
                piece.AddComponent<StructureGhostSwapper>();
                var ingredient = piece.AddComponent<StructureCraftingNodeIngredient>();
                ingredient.OnValidate();
                ingredient._itemId = StickId;
                ingredient._requiresAllPreviousIngredients = false;
                pieces.Add(ingredient);
            }
        }

        return pieces;
    }

    /// <summary>The sticks for the crates come on top of what the sled needs.</summary>
    private static void AskFor(StructureCraftingNode node, Il2CppSystem.Collections.Generic.List<StructureCraftingNodeIngredient> pieces)
    {
        foreach (var link in node._craftingIngredientLinks)
        {
            if (link?.Ingredient == null || link.Ingredient.ItemId != StickId || link._ingredients == null)
                continue;
            foreach (var piece in pieces)
                link._ingredients.Add(piece);
            link.Ingredient.Count += pieces.Count;
            return;
        }

        node._craftingIngredientLinks.Add(new StructureCraftingNode.CraftingIngredientLink
        {
            Ingredient = new StructureCraftingRecipeIngredient { ItemId = StickId, Count = pieces.Count },
            _ingredients = pieces,
        });
    }

    private static Texture2D Page()
    {
        // As big as the game's own pages.
        var (width, height) = (1024, 1024);
        var pages = ItemTools.GetHeldPrefab(ItemTools.Identifiers.BlueprintBook).GetComponent<BlueprintBookController>()._pages._pages;
        foreach (var page in pages)
        {
            if (page?._pageImage == null)
                continue;
            (width, height) = (page._pageImage.width, page._pageImage.height);
            break;
        }

        while (width > 1100 || height > 1100)
            (width, height) = (width / 2, height / 2);
        var picture = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "Expanded cargo cart page", hideFlags = HideFlags.HideAndDontSave };
        picture.LoadRawTextureData(PagePicture.Draw(width, height));
        picture.Apply(false, true);
        return picture;
    }
}
