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
    private static readonly List<Vector3> Others = new(); // Where the other things lie, as seen from the layout.
    private static Vector3 _spot; // The same way.
    private static bool _placed;
    private static float _scale;
    private static Vector3 _cameraWas;
    private static Quaternion _stands = Quaternion.identity; // How the model stands in what the player picks up.
    private static float _size = 1f;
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
        (_placed, _scale, _stands, _size) = (false, 0f, Quaternion.identity, 1f);
        Others.Clear();
    }

    public static void Build(ItemData data)
    {
        Forget();
        var there = ItemTools.GetInventoryLayoutItemGroup(KnightBag.ItemId);
        if (there != null && there.name != ModelName && !there.transform.parent.gameObject.activeSelf)
        {
            // The game's own place lies in "UnusedInventoryLayoutGroups", which is always off. It must not be found again.
            there._itemId = 0;
        }
        else if (there != null)
        {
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

        FindOthers(pattern.transform.parent);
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
        CoreLog.Info($"knight v: has a place in the inventory, look: {_look}, {Others.Count} other things there");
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

        var root = source.transform.root;
        _stands = Quaternion.Inverse(root.rotation) * source.transform.rotation;
        _size = source.transform.lossyScale.x / root.lossyScale.x;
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

    /// <summary>Done while loading: asking the game for all of them took over 100 ms with the inventory open.</summary>
    private static void FindOthers(Transform layout)
    {
        void Add(Component root)
        {
            if (root == null)
                return;
            Note(root.GetComponentsInChildren<LayoutItem>(true));
            Note(root.GetComponentsInChildren<InventoryArmourItem>(true));
            Note(root.GetComponentsInChildren<InventoryClothingItem>(true));
            Note(root.GetComponentsInChildren<InventoryBackpackItem>(true));
        }

        void Note<T>(IEnumerable<T> items) where T : Component
        {
            foreach (var item in items)
                Others.Add(layout.InverseTransformPoint(item.transform.position));
        }

        Add(LocalPlayer.Inventory);
        // The mat for crafting is a hole in the inventory only as long as nothing lies on it.
        if (GameState.CraftingSystem != null)
            Add(GameState.CraftingSystem);
    }

    /// <summary>
    /// In the part of the inventory that is seen when it opens: on the ground beside the bag, where the game puts nothing, or else where most room is.
    /// </summary>
    private static void FindSpot(Camera camera)
    {
        var layout = _group.transform.parent;
        // One matrix instead of a call into the game for every thing.
        var see = camera.projectionMatrix * camera.worldToCameraMatrix * layout.localToWorldMatrix;
        var wide = camera.aspect;
        var seen = new List<(float X, float Y, Vector3 At)>();
        foreach (var at in Others)
        {
            var depth = see.m30 * at.x + see.m31 * at.y + see.m32 * at.z + see.m33;
            if (depth <= 0f)
                continue;
            var x = ((see.m00 * at.x + see.m01 * at.y + see.m02 * at.z + see.m03) / depth + 1f) / 2f;
            var y = ((see.m10 * at.x + see.m11 * at.y + see.m12 * at.z + see.m13) / depth + 1f) / 2f;
            if (x is > -0.1f and < 1.1f && y is > -0.1f and < 1.1f)
                seen.Add((x, y, at));
        }

        var spot = KnightBagRules.SpotInView(seen.Select(t => (t.X, t.Y)).ToList(), wide);
        // On the ground: as deep as the things around it lie.
        var up = LocalPlayer.Transform.up;
        var feet = LocalPlayer.Transform.position;
        var heights = seen.OrderBy(t => (t.X - spot.X) * (t.X - spot.X) + (t.Y - spot.Y) * (t.Y - spot.Y)).Take(7)
            .Select(t => Vector3.Dot(layout.TransformPoint(t.At) - feet, up)).OrderBy(h => h).ToList();
        var height = heights.Count == 0 ? 0f : heights[heights.Count / 2];
        var ray = camera.ViewportPointToRay(new Vector3(spot.X, spot.Y, 0f));
        var down = Vector3.Dot(ray.direction, up);
        var far = down < -0.05f ? (height - Vector3.Dot(ray.origin - feet, up)) / down : 1f;
        // Stones and slopes can be higher than the bag: never inside them.
        if (Physics.Raycast(ray, out var ground, far, camera.cullingMask, QueryTriggerInteraction.Ignore))
            far = ground.distance;
        _spot = layout.InverseTransformPoint(ray.origin + ray.direction * far);
        _placed = true;
        CoreLog.Info(FormattableString.Invariant($"knight v: lies in the inventory at {spot.X:0.00} {spot.Y:0.00} of the screen, {far:0.00} m from the camera, room {spot.Room:0.00}, {seen.Count} of {Others.Count} places in view"));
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
        Settle(now);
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

    /// <summary>A model in the picture of the inventory's camera that can be pointed at.</summary>
    private static bool CanBeSeen()
    {
        if (Shown() is not { } item || item.GetComponentInChildren<Collider>() == null)
            return false;
        var renderer = item.GetComponentInChildren<Renderer>();
        var camera = LocalPlayer.Inventory.CameraController?.Camera;
        if (renderer == null || camera == null)
            return false;
        var at = camera.WorldToViewportPoint(renderer.bounds.center);
        return renderer.enabled && at.z > 0f && at.x is > 0f and < 1f && at.y is > 0f and < 1f && (camera.cullingMask & (1 << renderer.gameObject.layer)) != 0;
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
    private static void Settle(float now)
    {
        if (!_ours || Shown() is not { } item)
            return;
        var renderers = item.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return;
        if (!_placed)
        {
            // The camera flies to its place when the inventory opens.
            var camera = LocalPlayer.Inventory.CameraController?.Camera;
            if (camera == null)
                return;
            var at = LocalPlayer.Transform.InverseTransformPoint(camera.transform.position);
            var still = (at - _cameraWas).sqrMagnitude < 0.0001f;
            _cameraWas = at;
            if (!still && now - _opened < 1f)
                return;
            FindSpot(camera);
        }

        var up = LocalPlayer.Transform.up;
        var place = _group.transform.parent.TransformPoint(_spot);
        var model = item.GetComponentInChildren<ItemRenderable>()?.transform;
        if (model != null)
        {
            model.rotation = Quaternion.LookRotation(LocalPlayer.Transform.right, up) * Quaternion.Euler(0f, -30f, 0f) * _stands;
            Resize(model, _scale == 0f ? 1f : _scale);
        }

        var bounds = Around(renderers);
        if (model != null && _scale == 0f)
        {
            var camera = LocalPlayer.Inventory.CameraController.Camera;
            var high = 2f * Vector3.Distance(camera.transform.position, place) * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2f);
            _scale = KnightBagRules.Scale(bounds.size.magnitude, high);
            CoreLog.Info(FormattableString.Invariant($"knight v: {bounds.size.x:0.00} x {bounds.size.y:0.00} x {bounds.size.z:0.00} m, shown at {_scale:0.00} of its size, the picture is {high:0.00} m high"));
            Resize(model, _scale);
            bounds = Around(renderers);
        }

        var half = Mathf.Abs(bounds.extents.x * up.x) + Mathf.Abs(bounds.extents.y * up.y) + Mathf.Abs(bounds.extents.z * up.z);
        var away = place - (bounds.center - up * half);
        if (away.magnitude > Slack)
            _group.transform.position += away;
    }

    private static void Resize(Transform model, float scale) => model.localScale = Vector3.one * (_size * scale / model.parent.lossyScale.x);

    private static Bounds Around(IReadOnlyList<Renderer> renderers)
    {
        var bounds = renderers[0].bounds;
        for (var i = 1; i < renderers.Count; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds;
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
        // As the mouse: what the camera meets first at that point.
        var seen = CanBeSeen();
        var met = Physics.Raycast(camera.ViewportPointToRay(new Vector3(at.x, at.y, 0f)), out var hit, 20f, camera.cullingMask, QueryTriggerInteraction.Collide) ? hit.collider : null;
        var first = met != null && met.GetComponentInParent<InventoryLayoutItemGroup>() == _group;
        item.OnMouseEnter();
        var pointed = item.IsHighlighted;
        _group.OnInteractWithItem(new UnityEngine.InputSystem.InputAction.CallbackContext());
        return FormattableString.Invariant($"{(seen && pointed && first ? "PASS" : "FAIL")} clicked, on the screen at {at.x:0.00} {at.y:0.00}, in the picture {seen}, under the mouse there {(met == null ? "nothing" : first ? "the Knight V" : met.name)}, reacts to the mouse {pointed}");
    }

    public static string Describe() => Ready ? $"place in the inventory: {_look}" : $"NO place in the inventory {_look}";
}
