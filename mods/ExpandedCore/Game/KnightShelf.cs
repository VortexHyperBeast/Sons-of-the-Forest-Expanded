using Sons.Inventory;
using Sons.Items.Core;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// The Knight V as a thing that lies in the opened inventory and can be clicked. The game has no place for it there, so it gets one the way
/// RedLoader makes them for new items; its look is copied from the game's own model at run time.
/// </summary>
internal static class KnightShelf
{
    private const int Pattern = 449; // Devil's club: the group RedLoader itself copies.
    private const string ModelName = "Expanded Knight V";
    private const float Slack = 0.01f;

    private static InventoryLayoutItemGroup _group;
    private static bool _ours;
    private static Vector3 _spot; // As seen from the layout.
    private static float _room;
    private static string _look = "";
    private static float _opened;
    private static float _tried;
    private static bool _seen;
    private static bool _woken;

    /// <summary>RedLoader leaves these empty, and the game's memory cleaning then takes them away while they are used (see PrinterItems).</summary>
    private static readonly List<UnityEngine.Events.UnityEventBase> Kept = new();

    /// <summary>Without it nothing may be stored.</summary>
    public static bool Ready => _group != null;

    public static void Forget()
    {
        _group = null;
        _ours = false;
        _look = "";
        (_opened, _tried, _seen, _woken) = (0f, 0f, false, false);
    }

    public static void Build(ItemData data)
    {
        Forget();
        var there = ItemTools.GetInventoryLayoutItemGroup(KnightBag.ItemId);
        if (there != null)
        {
            // The game has a place for it, but it stayed empty in the first test: Watch wakes it, or replaces it when that does not help.
            (_group, _ours, _look) = (there, there.name == ModelName, "a place that was there already");
            CoreLog.Info($"knight v: the inventory has a place for it already: {State()}");
            return;
        }

        BuildOwn(data);
    }

    private static void BuildOwn(ItemData data)
    {
        Forget();
        var pattern = ItemTools.GetInventoryLayoutItemGroup(Pattern);
        if (pattern == null)
        {
            CoreLog.Fail("knight v: the inventory's layout was not found, so it cannot be stored");
            return;
        }

        FindSpot(pattern.transform.parent);
        var model = CopyModel(data._heldPrefab, "held") ?? CopyModel(data._pickupPrefab, "lying");
        var group = model != null ? WithModel(model, data) : WithGameRenderable(pattern, data);
        if (group == null)
        {
            CoreLog.Fail("knight v: no model for the inventory was found, so it cannot be stored");
            return;
        }

        foreach (var part in group.GetComponentsInChildren<Endnight.Rendering.AssetReferenceRenderable>(true))
        {
            if (part.__onRenderableLoaded_k__BackingField == null)
                Kept.Add(part.__onRenderableLoaded_k__BackingField = new UnityEngine.Events.UnityEvent<Transform>());
            if (part.__onRenderableUnloaded_k__BackingField == null)
                Kept.Add(part.__onRenderableUnloaded_k__BackingField = new UnityEngine.Events.UnityEvent());
        }

        (_group, _ours) = (group, true);
        CoreLog.Info(FormattableString.Invariant($"knight v: has a place in the inventory at {_spot.x:0.00} {_spot.y:0.00} {_spot.z:0.00}, {_room:0.00} m to the next thing, look: {_look}"));
    }

    private static InventoryLayoutItemGroup WithModel(GameObject model, ItemData data)
    {
        new ItemTools.ItemBuilder(model, data, true).SetGroupName(ModelName).AddInventoryItem();
        UnityEngine.Object.Destroy(model.transform.parent.gameObject);
        return ItemTools.GetInventoryLayoutItemGroup(KnightBag.ItemId);
    }

    /// <summary>For a model that the game only loads when it is needed: let the game load it here too.</summary>
    private static InventoryLayoutItemGroup WithGameRenderable(InventoryLayoutItemGroup pattern, ItemData data)
    {
        var source = data._pickupPrefab == null ? null : data._pickupPrefab.GetComponentInChildren<ItemRenderable>(true);
        source ??= data._heldPrefab == null ? null : data._heldPrefab.GetComponentInChildren<ItemRenderable>(true);
        if (source == null || source._baseRenderable == null)
            return null;
        var copy = UnityEngine.Object.Instantiate(pattern.gameObject, pattern.transform.parent);
        copy.SetActive(false);
        copy.name = ModelName;
        var group = copy.GetComponent<InventoryLayoutItemGroup>();
        group._itemId = data._id;
        group._itemData = data;
        group._isOneToOneCollection = true;
        group._startDisabled = false;
        var eat = copy.GetComponent<InventoryEdibleItem>();
        if (eat != null)
            UnityEngine.Object.Destroy(eat);
        foreach (var shown in copy.GetComponentsInChildren<ItemRenderable>(true))
        {
            shown.SetSkipOnValidate(true);
            shown._itemId = data._id;
            shown._hasVariations = false;
            shown._useVariations = false;
            shown._useAnimated = false;
            shown.SetRenderable(source._baseRenderable);
        }

        copy.SetActive(true);
        _look = "loaded by the game";
        return group;
    }

    /// <summary>Only the visible meshes, without the wheel's logic, lights and sounds.</summary>
    private static GameObject CopyModel(Transform prefab, string name)
    {
        if (prefab == null)
            return null;
        // The holder is off, so nothing of the copy runs or is seen before it lies in the inventory.
        var holder = new GameObject($"{ModelName} holder");
        holder.SetActive(false);
        var model = new GameObject(ModelName);
        model.transform.SetParent(holder.transform, false);
        var parts = 0;
        var box = new Bounds();
        foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
        {
            var mesh = MeshOf(renderer);
            if (mesh == null || !renderer.enabled || !IsOn(renderer.transform, prefab) || IsFar(renderer.name))
                continue;
            var part = new GameObject(renderer.name);
            part.transform.SetParent(model.transform, false);
            var from = renderer.transform;
            part.transform.localPosition = prefab.InverseTransformPoint(from.position);
            part.transform.localRotation = Quaternion.Inverse(prefab.rotation) * from.rotation;
            var (size, whole) = (from.lossyScale, prefab.lossyScale);
            part.transform.localScale = new Vector3(size.x / whole.x, size.y / whole.y, size.z / whole.z);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            for (var corner = 0; corner < 8; corner++)
            {
                var bounds = mesh.bounds;
                var side = new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                var point = model.transform.InverseTransformPoint(part.transform.TransformPoint(bounds.center + Vector3.Scale(bounds.extents, side)));
                if (parts == 0 && corner == 0)
                    box = new Bounds(point, Vector3.zero);
                else
                    box.Encapsulate(point);
            }

            parts++;
        }

        if (parts == 0)
        {
            UnityEngine.Object.Destroy(holder);
            return null;
        }

        var collider = model.AddComponent<BoxCollider>();
        collider.center = box.center;
        collider.size = box.size;
        // The inventory's own camera and mouse only see this layer.
        var layer = LayerMask.NameToLayer("Inventory");
        foreach (var part in model.GetComponentsInChildren<Transform>(true))
            part.gameObject.layer = layer;
        _look = FormattableString.Invariant($"{name} model, {parts} part(s), {box.size.x:0.00} x {box.size.y:0.00} x {box.size.z:0.00} m");
        return model;
    }

    private static Mesh MeshOf(Renderer renderer)
    {
        if (renderer.TryCast<SkinnedMeshRenderer>() is { } skinned)
            return skinned.sharedMesh;
        var filter = renderer.TryCast<MeshRenderer>() == null ? null : renderer.GetComponent<MeshFilter>();
        return filter == null ? null : filter.sharedMesh;
    }

    /// <summary>A prefab is never active itself, only its parts tell.</summary>
    private static bool IsOn(Transform part, Transform root)
    {
        for (var at = part; at != null && at != root; at = at.parent)
        {
            if (!at.gameObject.activeSelf)
                return false;
        }

        return true;
    }

    /// <summary>The coarser meshes for a distance.</summary>
    private static bool IsFar(string name) =>
        new[] { "LOD1", "LOD2", "LOD3", "LOD4" }.Any(l => name.Contains(l, StringComparison.OrdinalIgnoreCase));

    private static void FindSpot(Transform layout)
    {
        var things = new List<Vector3>();
        void Add(Component root)
        {
            if (root == null)
                return;
            foreach (var item in root.GetComponentsInChildren<LayoutItem>(true))
                things.Add(LocalPlayer.Transform.InverseTransformPoint(item.transform.position));
            foreach (var item in root.GetComponentsInChildren<InventoryArmourItem>(true))
                things.Add(LocalPlayer.Transform.InverseTransformPoint(item.transform.position));
            foreach (var item in root.GetComponentsInChildren<InventoryClothingItem>(true))
                things.Add(LocalPlayer.Transform.InverseTransformPoint(item.transform.position));
            foreach (var item in root.GetComponentsInChildren<InventoryBackpackItem>(true))
                things.Add(LocalPlayer.Transform.InverseTransformPoint(item.transform.position));
        }

        Add(LocalPlayer.Inventory);
        // The mat for crafting is a hole in the inventory only as long as nothing lies on it.
        if (GameState.CraftingSystem != null)
            Add(GameState.CraftingSystem);
        var spot = KnightBagRules.FreeSpot(things.Select(t => (t.x, t.z)).ToList());
        var heights = things.OrderBy(t => new Vector2(t.x - spot.X, t.z - spot.Z).sqrMagnitude).Take(7).Select(t => t.y).OrderBy(y => y).ToList();
        var place = new Vector3(spot.X, heights.Count == 0 ? 0f : heights[heights.Count / 2], spot.Z);
        _spot = layout.InverseTransformPoint(LocalPlayer.Transform.TransformPoint(place));
        _room = spot.Room;
        CoreLog.Info($"knight v: {things.Count} other things lie in the inventory");
    }

    /// <summary>The next opening is a new chance to look.</summary>
    public static void Closed() => _opened = 0f;

    /// <summary>
    /// While the inventory is open and one is stored: it has to be seen there. If not, first the game's own place is woken, then ours replaces it,
    /// and if that is empty too there is no place any more: then the player gets it back into the hands.
    /// </summary>
    public static void Watch(float now)
    {
        if (!Ready)
            return;
        if (_opened == 0f)
            (_opened, _tried, _seen) = (now, now, false);
        Settle();
        if (_seen)
            return;
        switch (KnightBagRules.Look(CanBeSeen(), Shown() != null, now - _tried))
        {
            case KnightBagRules.Sight.Wait:
                return;
            case KnightBagRules.Sight.Seen:
                _seen = true;
                CoreLog.Info($"knight v: is to be seen in the inventory: {_look}");
                return;
        }

        CoreLog.Info($"knight v: is not to be seen in the inventory: {State()}");
        if (!_woken)
        {
            Wake();
            (_woken, _tried) = (true, now);
        }
        else if (!_ours)
        {
            // Two places with the same number: the game's own one must not be found again.
            _group._itemId = 0;
            _group.gameObject.SetActive(false);
            BuildOwn(ItemDatabaseManager.ItemById(KnightBag.ItemId));
            if (Ready)
                _group.RefreshItems();
            (_opened, _tried, _woken) = (now, now, true);
        }
        else
        {
            CoreLog.Fail("knight v: cannot be shown in the inventory, so it is not stored any more");
            _group.gameObject.SetActive(false);
            _group._itemId = 0;
            Forget();
            _look = "it could not be shown";
        }
    }

    private static void Wake()
    {
        _group._startDisabled = false;
        _group.gameObject.SetActive(true);
        _group.RefreshItems();
        CoreLog.Info($"knight v: woke its place: {State()}");
    }

    /// <summary>A model in front of the inventory's camera or a bit beside it, where moving the mouse leads, that can be pointed at.</summary>
    private static bool CanBeSeen()
    {
        if (Shown() is not { } item || item.GetComponentInChildren<Collider>() == null)
            return false;
        var renderer = item.GetComponentInChildren<Renderer>();
        var camera = LocalPlayer.Inventory.CameraController?.Camera;
        if (renderer == null || camera == null)
            return false;
        var at = camera.WorldToViewportPoint(renderer.bounds.center);
        return renderer.enabled && at.z > 0f && at.x is > -1f and < 2f && at.y is > -1f and < 2f && (camera.cullingMask & (1 << renderer.gameObject.layer)) != 0;
    }

    private static string State()
    {
        var path = _group.name;
        for (var at = _group.transform.parent; at != null && at != LocalPlayer.Inventory.transform; at = at.parent)
            path = $"{at.name}{(at.gameObject.activeSelf ? "" : " (off)")}/{path}";
        var items = new List<string>();
        foreach (var item in _group._layoutItems)
        {
            items.Add(item == null
                ? "none"
                : $"{(item.gameObject.activeSelf ? "on" : "off")}, {item.GetComponentsInChildren<Renderer>(true).Length} model(s), {item.GetComponentsInChildren<Collider>(true).Length} collider(s)");
        }

        return $"{path}, {(_group.gameObject.activeSelf ? "on" : "off")}, starts {(_group._startDisabled ? "off" : "on")}, one to one {_group._isOneToOneCollection}, {items.Count} thing(s): {string.Join("; ", items)}";
    }

    /// <summary>For tests.</summary>
    public static string SeenNow() => Ready && CanBeSeen() ? $"PASS it is to be seen: {_look}" : $"FAIL it is not to be seen: {(Ready ? State() : _look)}";

    /// <summary>
    /// While the inventory is open: stands it onto its place. The group has an animation that moves its things, so this looks at where it is seen.
    /// </summary>
    private static void Settle()
    {
        if (!_ours || Shown() is not { } item)
            return;
        var renderers = item.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return;
        var up = LocalPlayer.Transform.up;
        var model = item.GetComponentInChildren<BoxCollider>()?.transform;
        if (model != null && model.name.StartsWith(ModelName, StringComparison.Ordinal))
        {
            var width = model.GetComponent<BoxCollider>().size;
            model.rotation = Quaternion.LookRotation(LocalPlayer.Transform.right, up) * Quaternion.Euler(0f, -30f, 0f);
            var parent = model.parent.lossyScale;
            model.localScale = Vector3.one * (KnightBagRules.Scale(MathF.Max(width.x, width.z), _room) / parent.x);
        }

        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers.Skip(1))
            bounds.Encapsulate(renderer.bounds);
        var half = Mathf.Abs(bounds.extents.x * up.x) + Mathf.Abs(bounds.extents.y * up.y) + Mathf.Abs(bounds.extents.z * up.z);
        var away = _group.transform.parent.TransformPoint(_spot) - (bounds.center - up * half);
        if (away.magnitude > Slack)
            _group.transform.position += away;
    }

    /// <summary>What lies there now, null when it is not to be seen.</summary>
    private static InventoryLayoutItem Shown()
    {
        foreach (var item in _group._layoutItems)
        {
            if (item != null && item.gameObject.activeInHierarchy)
                return item;
        }

        return null;
    }

    /// <summary>For tests: what a click of the mouse does when it points at it.</summary>
    public static string Click()
    {
        if (!Ready)
            return "FAIL it has no place in the inventory";
        if (Shown() is not { } item)
            return "FAIL it is not to be seen in the inventory (or that is closed)";
        var camera = LocalPlayer.Inventory.CameraController?.Camera;
        var renderer = item.GetComponentInChildren<Renderer>();
        var collider = item.GetComponentInChildren<Collider>();
        if (renderer == null || collider == null || camera == null)
            return $"FAIL model {renderer != null}, can be pointed at {collider != null}, camera {camera != null}";
        var at = camera.WorldToViewportPoint(renderer.bounds.center);
        var seen = at.z > 0f && at.x is > -0.5f and < 1.5f && at.y is > -0.5f and < 1.5f && (camera.cullingMask & (1 << renderer.gameObject.layer)) != 0;
        item.OnMouseEnter();
        var pointed = item.IsHighlighted;
        _group.OnInteractWithItem(new UnityEngine.InputSystem.InputAction.CallbackContext());
        return FormattableString.Invariant($"{(seen && pointed ? "PASS" : "FAIL")} clicked, on the screen at {at.x:0.00} {at.y:0.00} (0 to 1, a bit more is reached by moving the mouse), seen by the camera {seen}, reacts to the mouse {pointed}");
    }

    public static string Describe() => Ready ? $"place in the inventory: {_look}" : $"NO place in the inventory {_look}";
}
