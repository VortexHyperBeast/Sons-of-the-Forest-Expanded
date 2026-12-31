using System.Reflection;
using HarmonyLib;
using Sons.Crafting.Structures;
using Sons.Electricity;
using Sons.Weapon;
using SonsSdk;
using SonsSdk.Building;
using SonsSdk.Networking;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ExpandedCore;

/// <summary>The page in the blueprint book, and what is built from it: a lamp of the game without its looks, which brings wires, power and damage.</summary>
internal static class PrinterPlans
{
    // Saved in worlds and sent between players: never change them. RedLoader takes the number before a recipe for its unfinished blueprint.
    public const int FirstPrefab = 8390740;
    private const int PrinterRecipe = 8390741;
    private const int LaptopRecipe = 8390743;
    private const int PrinterBuilt = 8390744;
    private const int LaptopBuilt = 8390745;
    public const int PrinterDevice = 8390746;
    public const int LaptopDevice = 8390747;
    public const int PartsPickup = 8390748;
    public const int LaptopPickup = 8390749;
    public const int PaperPickup = 8390750;
    public const int LastPrefab = PaperPickup;

    private const int LegLamp = 85;
    private const int CircuitBoard = 416;
    private const int Wire = 418;
    private const int DuctTape = 419;
    private const float PrinterDrain = 20f;
    private const float LaptopDrain = 5f;
    private const float SamePlace = 0.05f;
    private const string PageTitle = "BLUEPRINT_PAGE_EXPANDED_3D_PRINTER";

    private static readonly int[] PrinterNeeds = { PrinterItems.Parts, CircuitBoard, CircuitBoard, Wire, Wire, Wire, Wire, DuctTape, DuctTape };
    private static readonly int[] LaptopNeeds = { PrinterItems.Laptop };
    private static readonly List<Il2CppSystem.Object> Kept = new();
    private static readonly HashSet<int> PaidBack = new();
    private static ScrewStructureRegistration _printer;
    private static ScrewStructureRegistration _laptop;
    private static Texture2D _page;
    private static bool _listening;

    public static bool IsOurs(StructureRecipe recipe) => recipe && recipe._id is PrinterRecipe or LaptopRecipe;

    public static bool IsLaptop(StructureRecipe recipe) => recipe._id == LaptopRecipe;

    public static StructureRecipe Recipe(bool laptop) =>
        CustomBlueprintManager.GetProcessedRecipes().First(r => r._id == (laptop ? LaptopRecipe : PrinterRecipe));

    /// <summary>
    /// RedLoader makes its first blueprint when the game scene is ready, and sometimes a world is loaded earlier than that. False: not yet.
    /// </summary>
    public static bool Ready()
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Static;
        var made = typeof(CustomBlueprintManager).GetField("_craftingNodePrefab", hidden);
        if (made == null || IsThere(made))
            return true;
        try
        {
            typeof(CustomBlueprintManager).GetMethod("InitializePrefabs", hidden)?.Invoke(null, null);
        }
        catch (TargetInvocationException e)
        {
            CoreLog.Info($"printers: blueprints cannot be made yet: {e.InnerException?.Message}");
        }

        return IsThere(made);
    }

    private static bool IsThere(FieldInfo field) => field.GetValue(null) is StructureCraftingNode node && node;

    /// <summary>For each start of a game: the recipes stay from the last one, the game's list of recipes does not.</summary>
    public static void Register(Transform printer, Transform laptop)
    {
        _printer ??= Describe(printer, PrinterRecipe, "Expanded3DPrinterRecipe", PrinterNeeds);
        _laptop ??= Describe(laptop, LaptopRecipe, "ExpandedPrinterLaptopRecipe", LaptopNeeds);
        if (!_listening)
            CustomBlueprintManager.OnCraftingNodeCreated.Subscribe(NodeCreated);
        _listening = true;
        CustomBlueprintManager.SetupObjectAsCraftingNode(_printer);
        CustomBlueprintManager.SetupObjectAsCraftingNode(_laptop);
        if (!StructureCraftingSystem.TryGetInstance(out var system) || !system._recipeDatabase.TryGetRecipeById(LegLamp, out var lamp))
            throw new InvalidOperationException("the game's lamp was not found");

        var recipes = new[] { Recipe(false), Recipe(true) };
        var templates = new List<GameObject> { _printer.prefab, _laptop.prefab };
        foreach (var recipe in recipes)
        {
            Keep(recipe._builtPrefab);
            Keep(recipe._structureNodePrefab);
            templates.Add(recipe._builtPrefab);
            templates.Add(recipe._structureNodePrefab);
            recipe._alignToSurface = false;
            // Not even in creative mode: the page only opens with the printed blueprint.
            recipe._isDiscovered = false;
            recipe._isDiscoveredInCreative = false;
            recipe._recipePageId = PrinterItems.Paper;
        }

        MakeBuilt(recipes[0], lamp, printer, PrinterDrain, 0.45f, PrinterBuilt);
        MakeBuilt(recipes[1], lamp, laptop, LaptopDrain, 0f, LaptopBuilt);
        Hide(templates);
        AddPage(recipes[0], recipes[1]);
    }

    /// <summary>Each piece of the model stands for one thing to add.</summary>
    private static ScrewStructureRegistration Describe(Transform source, int id, string name, int[] needs)
    {
        var prefab = new GameObject("ExpandedPrinter" + id);
        var model = PrinterItems.Model(source);
        model.transform.SetParent(prefab.transform, false);
        var pieces = needs.Length == 1
            ? new List<GameObject> { model }
            : model.GetComponentsInChildren<MeshRenderer>(true).OrderBy(r => r.name != "Body").Select(r => r.gameObject).ToList();
        if (pieces.Count != needs.Length)
            CoreLog.Fail($"printers: {name} has {pieces.Count} pieces instead of {needs.Length}");
        foreach (var (piece, item) in pieces.Zip(needs))
        {
            var need = piece.AddComponent<StructureCraftingNodeIngredient>();
            need.OnValidate();
            need._itemId = item;
            need._requiresAllPreviousIngredients = true;
        }

        Object.DontDestroyOnLoad(prefab);
        prefab.hideFlags = HideFlags.HideAndDontSave;
        return new ScrewStructureRegistration(prefab, id, name);
    }

    private static void MakeBuilt(StructureRecipe recipe, StructureRecipe lamp, Transform device, float drain, float health, int prefab)
    {
        if (recipe._builtPrefab && recipe._builtPrefab.GetComponent<ElectricDeviceScrewStructure>())
            return;
        if (recipe._builtPrefab)
            EntityManager.UnregisterPrefab(recipe._builtPrefab.GetComponent<BoltEntity>());
        var built = Object.Instantiate(lamp._builtPrefab, PrinterItems.Holder);
        built.name = recipe.name.Replace("Recipe", "Structure");
        foreach (var part in new[] { "Renderables", "Collision", "DeviceSwitch" })
            Object.DestroyImmediate(built.transform.Find(part).gameObject);
        Object.DestroyImmediate(built.GetComponent<StructureDynamicParentColliderLodCallbacks>());
        foreach (var collider in built.GetComponents<Collider>())
            Object.DestroyImmediate(collider);

        built.GetComponent<ElectricDeviceScrewStructure>()._recipe = recipe;
        var destruction = built.GetComponent<ScrewStructureDestruction>();
        destruction._renderablesRootOverride = null;
        destruction._impactMaterialType = AudioImpactMaterial.None;
        destruction._impactParticleType = Sons.VFX.ParticleTypes.HitStone;
        destruction._structureHp = destruction._currentHp = Mathf.Max(1, Mathf.CeilToInt(destruction._structureHp * health));

        var light = built.GetComponent<ElectricLight>();
        light._lights.Clear();
        light._lightRenderers.Clear();
        light._powerDrain = drain;
        var flow = built.GetComponent<PowerFlowIndicator>();
        flow._hasPowerObjects.Clear();
        flow._noPowerObjects.Clear();
        flow._overloadedObjects.Clear();
        var off = built.GetComponent<ElectricDevicePoweredOff>();
        off._poweredOnObjects = new(0);
        off._poweredOnBehaviours = new(0);
        off._materialSwapData = new(0);

        var bounds = PrinterItems.BoundsOf(device) ?? new Bounds(Vector3.zero, Vector3.one * 0.3f);
        var box = built.AddComponent<BoxCollider>();
        box.center = bounds.center;
        box.size = bounds.size;
        // The wire goes to the lower corner at the back.
        var hook = built.transform.Find("WireHookPoint");
        hook.localPosition = bounds.center + Vector3.Scale(bounds.extents - Vector3.one * 0.03f, new Vector3(1f, -1f, 1f));
        var grip = hook.GetComponent<CapsuleCollider>();
        grip.center = Vector3.zero;
        grip.height = 0.3f;
        PrinterItems.Network(built, prefab);
        recipe._builtPrefab = built;
    }

    /// <summary>RedLoader leaves its templates in the middle of the world, where the game's last scene plays.</summary>
    private static void Hide(IEnumerable<GameObject> templates)
    {
        foreach (var template in templates)
        {
            if (template && template.transform.parent == null && template.transform.position.sqrMagnitude < 1f)
                template.transform.SetParent(PrinterItems.Holder, false);
        }
    }

    private static void AddPage(StructureRecipe printer, StructureRecipe laptop)
    {
        if (!_page)
            _page = PrinterItems.Picture("PrinterPage");
        var texts = LocalizationTools.ItemsTable;
        texts.AddEntry(PageTitle, "3D Printer");
        var pages = Book._pages._pages;
        var found = false;
        for (var i = 0; i < pages.Count; i++)
            found |= pages[i]._topRecipe == printer;
        if (!found)
        {
            CustomBlueprintManager.CreateBookPage(printer, laptop, _page);
            pages[pages.Count - 1]._pageTitleLocalizationId = PageTitle;
        }

        foreach (var (recipe, name) in new[] { (printer, "3D Printer"), (laptop, "Printer Laptop") })
        {
            if (!string.IsNullOrEmpty(recipe._localizationId))
                texts.AddEntry(recipe._localizationId, name);
        }
    }

    public static BlueprintBookController Book => ItemTools.GetHeldPrefab(ItemTools.Identifiers.BlueprintBook).GetComponent<BlueprintBookController>();

    /// <summary>RedLoader's list in there is not seen by the game's memory cleaning, and without this a later placement crashes the game.</summary>
    private static void Keep(GameObject thing)
    {
        if (thing && thing.GetComponent<UnityUtils.PrefabComponentEnabler>() is { } enabler && enabler.ComponentsToEnable.Get() is { } list)
            Kept.Add(list);
    }

    private static void NodeCreated(StructureCraftingNode node)
    {
        if (!IsOurs(node._recipe))
            return;
        Keep(node.gameObject);
        var root = node.transform;
        var bounds = new Bounds(root.position, Vector3.zero);
        foreach (var piece in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            bounds.Encapsulate(piece.bounds);
            piece.gameObject.AddComponent<StructureGhostSwapper>().Enable(false);
        }

        var box = node.GetComponent<BoxCollider>();
        box.center = bounds.center - root.position;
        box.size = bounds.size;
        var locator = root.Find("StructureInteractionObjects/UiLocator");
        if (locator)
            locator.localPosition = box.center;
    }

    public static void Reset() => PaidBack.Clear();

    // ---- unfinished blueprints ----

    /// <summary>The ones players have placed. RedLoader's templates lie in our holder, which belongs to no scene that counts.</summary>
    public static List<StructureCraftingNode> Placed()
    {
        var found = new List<StructureCraftingNode>();
        foreach (var node in Object.FindObjectsOfType<StructureCraftingNode>())
        {
            if (IsOurs(node._recipe) && node.transform.position != Vector3.zero)
                found.Add(node);
        }

        return found;
    }

    public static IEnumerable<HalfBuilt> Save() => Placed()
        .Select(n => new HalfBuilt(IsLaptop(n._recipe), HomePrinters.SpotOf(n.transform), n.transform.eulerAngles.y, n.CountAddedIngredients()));

    /// <summary>Usually the game has put them back itself. For the ones it has not.</summary>
    public static List<HalfBuilt> Restore(IReadOnlyCollection<HalfBuilt> saved)
    {
        var missing = new List<HalfBuilt>();
        if (saved.Count == 0 || !StructureCraftingSystem.TryGetInstance(out var system))
            return missing;
        var there = Placed();
        foreach (var plan in saved)
        {
            if (Find(there, plan))
                continue;
            system.PlaceStructureNode(Recipe(plan.IsLaptop), HomePrinters.VectorOf(plan.Place), Quaternion.Euler(0f, plan.Yaw, 0f), false, default, false, false, null);
            missing.Add(plan);
        }

        return missing;
    }

    /// <summary>In multiplayer they appear some frames after they were placed. Returns the ones still to come.</summary>
    public static List<HalfBuilt> Fill(IReadOnlyCollection<HalfBuilt> plans)
    {
        var there = Placed();
        var open = new List<HalfBuilt>();
        foreach (var plan in plans)
        {
            var node = Find(there, plan);
            if (node)
                node.SetAddedIngredients(plan.Added, true);
            else
                open.Add(plan);
        }

        return open;
    }

    private static StructureCraftingNode Find(IEnumerable<StructureCraftingNode> nodes, HalfBuilt plan) =>
        nodes.FirstOrDefault(n => IsLaptop(n._recipe) == plan.IsLaptop && HomePrinters.SpotOf(n.transform).Near(plan.Place, SamePlace));

    /// <summary>The game gives back what was put into a cancelled blueprint, but only its own items. It runs on the PC of the player who cancels.</summary>
    [HarmonyPatch(typeof(StructureCraftingNode), nameof(StructureCraftingNode.CancelStructure))]
    private static class CancelPatch
    {
        private static void Prefix(StructureCraftingNode __instance)
        {
            try
            {
                if (!__instance || !IsOurs(__instance._recipe) || !PaidBack.Add(__instance.GetInstanceID()))
                    return;
                var item = IsLaptop(__instance._recipe) ? PrinterItems.Laptop : PrinterItems.Parts;
                foreach (var link in __instance._craftingIngredientLinks)
                {
                    if (link?.Ingredient == null || link.Ingredient.ItemId != item)
                        continue;
                    for (var i = 0; i < link.AppliedCount; i++)
                    {
                        // What a guest puts on the ground is not in the host's save and goes with the guest: into the bag, if it fits.
                        if (BoltNetwork.isClient && CartItems.Room(item) > 0 && LocalPlayer.Inventory.AddItem(item, 1, true, false, null))
                            continue;
                        HomePrinters.Drop(item, __instance.transform.position + Vector3.up * (0.4f + 0.3f * i));
                    }
                }
            }
            catch (Exception e)
            {
                CoreLog.Fail($"printers, cancelling: {e}");
            }
        }
    }
}
