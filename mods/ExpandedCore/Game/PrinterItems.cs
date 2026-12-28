using Bolt;
using Sons.Gameplay;
using Sons.Items.Core;
using SonsSdk;
using SonsSdk.Networking;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ExpandedCore;

/// <summary>
/// The three new items: parts of a printer, its laptop and the printed blueprint, with their models on the ground and in the inventory.
/// Parts of this and the other Printer files come from "Bring the Printer" by Luis David Choque Castro (MIT, THIRD-PARTY-NOTICES.md).
/// </summary>
internal static class PrinterItems
{
    // Saved in worlds and sent between players: never change them.
    public const int Parts = 8390;
    public const int Laptop = 8391;
    public const int Paper = 8392;

    private const string PickupEnding = "Pickup";
    private static readonly Dictionary<int, string> Names = new() { [Parts] = "3D Printer Parts", [Laptop] = "Printer Laptop", [Paper] = "3D Printer Blueprint" };

    // Each lies on its own spot of the inventory mat, relative to the inventory.
    private static readonly Dictionary<int, Vector3> Slots = new() { [Parts] = new(-2.45f, 0f, 1.75f), [Laptop] = new(-2.45f, 0f, 2.3f), [Paper] = new(-2.45f, 0f, 1.3f) };

    private static readonly List<UnityEngine.Events.UnityEventBase> Kept = new();
    private static Transform _holder;

    /// <summary>Switched off, so what lies in it is only there to be copied.</summary>
    public static Transform Holder
    {
        get
        {
            if (_holder)
                return _holder;
            var holder = new GameObject("ExpandedPrinterPrefabs");
            holder.SetActive(false);
            Object.DontDestroyOnLoad(holder);
            holder.hideFlags = HideFlags.HideAndDontSave;
            return _holder = holder.transform;
        }
    }

    public static string NameOf(int item) => Names[item];

    /// <summary>Has to be done before the game reads an inventory from a save.</summary>
    public static void Register()
    {
        if (!ItemDatabaseManager._instance)
            return;
        Register(Parts, "PrinterIcon", 5, "What is left of a broken 3D printer. With the printed blueprint it can be built again.");
        Register(Laptop, "PrinterLaptopIcon", 5, "Runs a 3D printer. With the printed blueprint it can be placed next to one.");
        Register(Paper, "PrinterPaperIcon", 10, "Fresh from the printer. Adds the 3D printer and its laptop to the blueprint book.");
    }

    private static void Register(int id, string picture, int most, string description)
    {
        if (ItemTools.IsItemRegistered(id))
            return;
        var icon = Picture(picture);
        var data = ItemTools.CreateAndRegisterItem(id, Names[id], most, icon, description);
        data._uiData._outlineIcon = icon;
        data._uiData._titlePlural = Names[id];
        data._type &= ~Sons.Items.Core.Types.CraftingMaterial;
        LocalizationTools.ItemsTable.AddEntry($"I_{id}_PLURAL", Names[id]);
    }

    public static Texture2D Picture(string name)
    {
        var picture = AssetLoaders.LoadTextureFromAssembly(typeof(PrinterItems).Assembly, $"Resources.{name}.png");
        picture.hideFlags = HideFlags.HideAndDontSave;
        return picture;
    }

    /// <summary>The thing on the ground, the same for every player.</summary>
    public static void MakePickup(int id, int prefab, GameObject model, float scale)
    {
        var name = Names[id] + PickupEnding;
        var old = ItemTools.GetPickupPrefab(id);
        if (old && old.name == name)
        {
            Object.Destroy(model);
            return;
        }

        SetLayer(model, ItemTools.GetPickupPrefab(ItemTools.Identifiers.DeerHide).GetComponent<PickUp>()._itemRenderable.gameObject.layer);
        model.transform.localScale = Vector3.one * scale;
        new ItemTools.ItemBuilder(model, ItemDatabaseManager.ItemById(id)).SetupPickup(model);
        Object.Destroy(model);
        var pickup = ItemTools.GetPickupPrefab(id);
        pickup.name = name;
        pickup.SetParent(Holder, false);
        pickup.gameObject.SetActive(true);
        Network(pickup.gameObject, prefab);
    }

    public static void MakeInventoryModel(int id, GameObject model, float scale, float turned = 0f)
    {
        if (ItemTools.GetInventoryLayoutItemGroup(id))
        {
            Object.Destroy(model);
            return;
        }

        SetLayer(model, LayerMask.NameToLayer("Inventory"));
        foreach (var part in model.GetComponentsInChildren<MeshRenderer>())
            part.gameObject.AddComponent<BoxCollider>();
        model.transform.localScale = Vector3.one * scale;
        new ItemTools.ItemBuilder(model, ItemDatabaseManager.ItemById(id)).AddInventoryItem(Slots[id]);
        Object.Destroy(model);
        var group = ItemTools.GetInventoryLayoutItemGroup(id);
        group.transform.localRotation = Quaternion.Euler(0f, turned, 0f);
        // RedLoader leaves these two empty, and the game's memory cleaning then takes them away while they are used.
        foreach (var part in group.GetComponentsInChildren<Endnight.Rendering.AssetReferenceRenderable>(true))
        {
            Kept.Add(part.__onRenderableLoaded_k__BackingField = new UnityEngine.Events.UnityEvent<Transform>());
            Kept.Add(part.__onRenderableUnloaded_k__BackingField = new UnityEngine.Events.UnityEvent());
        }
    }

    private static void SetLayer(GameObject model, int layer)
    {
        foreach (var part in model.GetComponentsInChildren<Transform>(true))
            part.gameObject.layer = layer;
    }

    /// <summary>Makes something known to the game's network, so that it can be placed for all players.</summary>
    public static void Network(GameObject thing, int prefab, string serializer = null)
    {
        var entity = thing.GetComponent<BoltEntity>();
        if (!entity)
            entity = thing.AddComponent<BoltEntity>();
        entity._prefabId = prefab;
        entity._sceneGuid = string.Empty;
        if (serializer != null)
        {
            entity._serializerGuid = serializer;
            entity._queryOptionIEntityBehaviour = QueryOptions.GetComponentsInChildren;
        }

        EntityManager.RegisterPrefab(entity);
    }

    /// <summary>A copy of only what can be seen of something, without what it does.</summary>
    public static GameObject Model(Transform source)
    {
        var model = new GameObject(source.name + "Model");
        var done = new HashSet<string>();
        foreach (var filter in Meshes(source))
        {
            if (!done.Add(filter.sharedMesh.name))
                continue;
            var part = new GameObject(filter.name);
            part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            part.AddComponent<MeshRenderer>().sharedMaterials = filter.GetComponent<MeshRenderer>().sharedMaterials;
            part.transform.SetParent(model.transform, false);
            part.transform.localPosition = source.InverseTransformPoint(filter.transform.position);
            part.transform.localRotation = Quaternion.Inverse(source.rotation) * filter.transform.rotation;
            part.transform.localScale = filter.transform.lossyScale;
        }

        return model;
    }

    /// <summary>Its size, seen from itself. Null when there is nothing to see.</summary>
    public static Bounds? BoundsOf(Transform root)
    {
        Bounds? all = null;
        foreach (var filter in Meshes(root))
        {
            var mesh = filter.sharedMesh.bounds;
            for (var corner = 0; corner < 8; corner++)
            {
                var side = new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                var point = root.InverseTransformPoint(filter.transform.TransformPoint(mesh.center + Vector3.Scale(mesh.extents, side)));
                var bounds = all ?? new Bounds(point, Vector3.zero);
                bounds.Encapsulate(point);
                all = bounds;
            }
        }

        return all;
    }

    /// <summary>The game keeps the broken look of some things next to the whole one.</summary>
    private static IEnumerable<MeshFilter> Meshes(Transform root) => root.GetComponentsInChildren<MeshFilter>(true)
        .Where(f => f.sharedMesh && !f.sharedMesh.name.Contains("Broken") && f.GetComponent<MeshRenderer>());

    public static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        var made = BoltNetwork.isRunning && prefab.GetComponent<BoltEntity>()
            ? BoltNetwork.Instantiate(prefab, position, rotation).gameObject
            : Object.Instantiate(prefab, position, rotation);
        made.SetActive(true);
        return made;
    }

    public static void Destroy(GameObject thing)
    {
        var entity = thing.GetComponent<BoltEntity>();
        if (entity && entity.isAttached)
            BoltNetwork.Destroy(thing);
        else
            Object.Destroy(thing);
    }
}
