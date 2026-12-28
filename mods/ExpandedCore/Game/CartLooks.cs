using Sons.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;

namespace ExpandedCore;

/// <summary>Draws the crates, and the logs and planks on top of them. Nothing of it can be touched: the carts drive as in the game.</summary>
internal sealed class CartLooks
{
    private const float LogThick = 0.24f;
    private const int MostLogs = 16;

    /// <summary>Where the crates of one kind of cart are, seen from the cart.</summary>
    /// <param name="Rear">Where things are hitched to it.</param>
    /// <param name="Front">Where it is hitched itself.</param>
    public readonly record struct Layout(Vector3[] Crates, Vector3 Size, Vector3 Logs, int LogsPerRow, Vector3 Prompt, Vector3 Rear, Vector3 Front);

    private static readonly Dictionary<Vector3, Mesh> Meshes = new();
    private static readonly Dictionary<int, (Mesh Mesh, Material Material, Quaternion Turn, float Scale, Vector3 Middle)?> Shapes = new();
    private static Mesh _round;
    private static Material _wood;

    private readonly GameObject _root;
    private readonly Transform _logs;
    private readonly int _perRow;
    private readonly List<GameObject> _pieces = new();
    private string _shown = "";

    public Layout Place { get; }
    public int Logs => _pieces.Count;
    public bool Alive => _root != null;

    public CartLooks(Transform cart, Layout place)
    {
        Place = place;
        _perRow = place.LogsPerRow;
        _root = new GameObject("Expanded crates") { layer = cart.gameObject.layer };
        _root.transform.SetParent(cart, false);
        foreach (var at in place.Crates)
            Draw(_root.transform, "crate", CrateMesh(place.Size), Wood, at, Quaternion.identity, 1f);
        _logs = new GameObject("logs").transform;
        _logs.SetParent(_root.transform, false);
        _logs.localPosition = place.Logs;
    }

    public void Show(bool on)
    {
        if (_root != null && _root.activeSelf != on)
            _root.SetActive(on);
    }

    public void Remove()
    {
        if (_root != null)
            UnityEngine.Object.Destroy(_root);
    }

    /// <summary>Long things lie on top, everything else is inside.</summary>
    public void Fill(Cart cart)
    {
        var things = cart.Things.Keys.Select(Cart.ItemOf).Distinct().Where(i => CartItems.InArms(i) && ShapeOf(i) != null).SelectMany(i => Enumerable.Repeat(i, cart.CountOf(i))).Take(MostLogs).ToList();
        var text = string.Join(',', things);
        if (text == _shown || _root == null)
            return;
        _shown = text;
        foreach (var piece in _pieces)
            UnityEngine.Object.Destroy(piece);
        _pieces.Clear();
        for (var i = 0; i < things.Count; i++)
        {
            var (mesh, material, turn, scale, middle) = ShapeOf(things[i]).Value;
            var (x, y) = CrateShape.LogAt(i, _perRow, LogThick);
            _pieces.Add(Draw(_logs, "log", mesh, material, new Vector3(x, y, 0f) - turn * (middle * scale), turn, scale));
        }
    }

    private static GameObject Draw(Transform parent, string name, Mesh mesh, Material material, Vector3 at, Quaternion turn, float scale)
    {
        var made = new GameObject(name) { layer = parent.gameObject.layer };
        var place = made.transform;
        place.SetParent(parent, false);
        place.localPosition = at;
        place.localRotation = turn;
        place.localScale = Vector3.one * scale;
        made.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = made.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.On;
        return made;
    }

    // ---- where ----

    /// <summary>The space the pictures of an object fill, seen from it. Works for prefabs too.</summary>
    public static Bounds? Measure(Transform root, Func<Renderer, bool> which = null)
    {
        Bounds? all = null;
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (renderer.name is "Shadows" or "TerrainBumpProjector" or "GrassPusher" || (which != null && !which(renderer)) || !renderer.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null)
                continue;
            var part = Seen(root, renderer);
            if (all is { } old)
            {
                old.Encapsulate(part);
                all = old;
            }
            else
            {
                all = part;
            }
        }

        return all;
    }

    private static Bounds Seen(Transform root, Renderer renderer)
    {
        var (own, at) = (renderer.localBounds, renderer.transform);
        var seen = new Bounds(root.InverseTransformPoint(at.TransformPoint(own.center)), Vector3.zero);
        for (var corner = 0; corner < 8; corner++)
        {
            var side = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1);
            seen.Encapsulate(root.InverseTransformPoint(at.TransformPoint(own.center + Vector3.Scale(own.extents, side))));
        }

        return seen;
    }

    /// <summary>On the roof, so that all four seats stay free.</summary>
    public static Layout OnGolfCart(GolfCartController cart)
    {
        var root = cart.transform;
        var all = Measure(root, r => r.enabled && r.gameObject.activeInHierarchy) ?? new Bounds(new Vector3(0f, 1f, 0f), new Vector3(1.3f, 2f, 2.6f));
        // The roof is whatever reaches the top. When it is one piece with the rest, the middle part is taken.
        var roof = Measure(root, r => r.enabled && r.gameObject.activeInHierarchy && Seen(root, r).max.y > all.max.y - 0.12f) ?? all;
        var forth = root.InverseTransformPoint(cart._frontLeftWheelRendererTransform.position).z >= root.InverseTransformPoint(cart._rearLeftWheelRendererTransform.position).z ? 1f : -1f;
        var wide = Mathf.Clamp(roof.size.x * 0.9f, 0.7f, 1.5f);
        var length = Mathf.Clamp(roof.size.z * (roof.size.z > all.size.z * 0.85f ? 0.55f : 0.85f), 0.8f, 1.8f);
        var size = new Vector3(wide / 2f - 0.03f, 0.26f, length);
        var (x, z) = (roof.center.x, roof.center.z);
        var y = TopOf(root, x, z, wide, all.max.y);
        var rear = forth > 0f ? all.min.z : all.max.z;
        return new Layout(
            new[] { new Vector3(x - wide / 4f, y, z), new Vector3(x + wide / 4f, y, z) },
            size,
            new Vector3(x, y + size.y + 0.04f, z),
            Mathf.Max(3, Mathf.FloorToInt(wide / LogThick)),
            new Vector3(x, y + size.y / 2f, z),
            new Vector3(x, 0f, rear - forth * 0.15f),
            Vector3.zero);
    }

    /// <summary>What can be touched is where it looks to be, unlike the space the game keeps for the picture: with that the crates hung in the air.</summary>
    private static float TopOf(Transform root, float x, float z, float wide, float most)
    {
        const float above = 1f, deepest = 0.6f;
        var top = float.MinValue;
        foreach (var collider in root.GetComponentsInChildren<Collider>())
        {
            if (!collider.enabled || collider.isTrigger)
                continue;
            foreach (var side in new[] { -0.3f, 0f, 0.3f })
            {
                var from = root.TransformPoint(new Vector3(x + side * wide, most + above, z));
                if (collider.Raycast(new Ray(from, -root.up), out var hit, above + deepest))
                    top = Mathf.Max(top, root.InverseTransformPoint(hit.point).y);
            }
        }

        return top > most + 0.05f || top < most - deepest ? most : top;
    }

    /// <summary>Two crates where the logs of the sled would lie. Also used for the blueprint, so that both look the same.</summary>
    public static Layout OnSled(Transform root, LogSledController sled)
    {
        var all = Measure(root) ?? new Bounds(new Vector3(0f, 0.4f, 0f), new Vector3(1.2f, 0.8f, 2.4f));
        var bed = sled._logsLayoutItemGroup == null ? new Vector3(all.center.x, all.center.y, all.center.z) : root.InverseTransformPoint(sled._logsLayoutItemGroup.transform.position);
        var length = Mathf.Clamp(all.size.z * 0.36f, 0.6f, 1f);
        var size = new Vector3(Mathf.Clamp(all.size.x * 0.75f, 0.6f, 1.1f), 0.5f, length);
        var z = Mathf.Clamp(bed.z, all.min.z + length, Mathf.Max(all.min.z + length, all.max.z - length));
        return new Layout(
            new[] { new Vector3(bed.x, bed.y, z - length / 2f - 0.03f), new Vector3(bed.x, bed.y, z + length / 2f + 0.03f) },
            size,
            new Vector3(bed.x, bed.y + size.y + 0.04f, z),
            Mathf.Max(3, Mathf.FloorToInt(size.x / LogThick)),
            new Vector3(bed.x, bed.y + size.y * 0.7f, z),
            new Vector3(bed.x, 0f, all.min.z - 0.1f),
            new Vector3(bed.x, 0f, all.max.z + 0.25f));
    }

    public static Layout OnGround()
    {
        var size = new Vector3(0.7f, 0.5f, 0.9f);
        return new Layout(new[] { Vector3.zero }, size, new Vector3(0f, size.y + 0.04f, 0f), 3, new Vector3(0f, size.y, 0f), Vector3.zero, Vector3.zero);
    }

    // ---- shapes ----

    public static Mesh CrateMesh(Vector3 size) => Meshes.TryGetValue(size, out var mesh) && mesh != null ? mesh : Meshes[size] = MeshOf(CrateShape.All(size.x, size.y, size.z), "Expanded crate");

    public static Mesh MeshOf(IEnumerable<CrateShape.Board> boards, string name)
    {
        var (places, sides, uvs, corners) = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<int>());
        var directions = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        var number = 0;
        foreach (var board in boards)
        {
            var middle = new Vector3(board.X, board.Y, board.Z);
            var half = new Vector3(board.Wide, board.High, board.Long) / 2f;
            // Every board shows another part of the wood.
            var shift = number++ * 0.37f % 1f;
            foreach (var side in directions)
            {
                var along = side.z == 0f ? Vector3.forward : Vector3.right;
                var across = Vector3.Cross(side, along);
                var first = places.Count;
                foreach (var (a, b) in new[] { (-1f, -1f), (-1f, 1f), (1f, 1f), (1f, -1f) })
                {
                    var corner = Vector3.Scale(half, side + along * a + across * b);
                    places.Add(middle + corner);
                    sides.Add(side);
                    uvs.Add(new Vector2(shift + Vector3.Dot(corner, across), Vector3.Dot(corner, along) + shift));
                }

                // The side that is seen has its corners clockwise.
                corners.AddRange(new[] { first, first + 2, first + 1, first, first + 3, first + 2 });
            }
        }

        var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = places.ToArray();
        mesh.normals = sides.ToArray();
        mesh.uv = uvs.ToArray();
        mesh.triangles = corners.ToArray();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>The wood of the game's own planks, or whatever wood there is.</summary>
    public static Material Wood
    {
        get
        {
            if (_wood != null)
                return _wood;
            _wood = MaterialOf(CartBlueprint.PlankId) ?? MaterialOf(CartBlueprint.LogId);
            if (_wood != null)
                return _wood;
            _wood = new Material(Shader.Find("HDRP/Lit")) { name = "Expanded wood", hideFlags = HideFlags.HideAndDontSave };
            _wood.SetColor("_BaseColor", new Color(0.36f, 0.25f, 0.15f));
            _wood.SetFloat("_Smoothness", 0.15f);
            CoreLog.Info("carts: no wood of the game was found, the crates are plain brown");
            return _wood;
        }
    }

    private static Material MaterialOf(int item) => PictureOf(item) is { } picture ? picture.sharedMaterial : null;

    private static MeshRenderer PictureOf(int item)
    {
        var prefab = CartItems.Find(item)?._pickupPrefab;
        if (prefab == null)
            return null;
        foreach (var renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (renderer.sharedMaterial != null && renderer.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null)
                return renderer;
        }

        return null;
    }

    /// <summary>How a long thing of the game is drawn: along the cart and as thick as our logs. Null for things that are not long.</summary>
    private static (Mesh Mesh, Material Material, Quaternion Turn, float Scale, Vector3 Middle)? ShapeOf(int item)
    {
        if (Shapes.TryGetValue(item, out var known) && (known == null || known.Value.Mesh != null))
            return known;
        var picture = PictureOf(item);
        if (picture == null)
        {
            // The game loads some pictures only when they are needed: a plain round log then.
            if (item != CartBlueprint.LogId && item != CartBlueprint.PlankId)
                return Shapes[item] = null;
            return Shapes[item] = (Round, Wood, Quaternion.Euler(90f, 0f, 0f), LogThick, Vector3.zero);
        }

        var mesh = picture.GetComponent<MeshFilter>().sharedMesh;
        var (size, middle) = (mesh.bounds.size, mesh.bounds.center);
        var longest = Mathf.Max(size.x, size.y, size.z);
        var way = longest == size.x ? Vector3.right : longest == size.y ? Vector3.up : Vector3.forward;
        var thick = way == Vector3.right ? Mathf.Max(size.y, size.z) : way == Vector3.up ? Mathf.Max(size.x, size.z) : Mathf.Max(size.x, size.y);
        if (thick <= 0f || longest < thick * 2f)
            return Shapes[item] = null;
        return Shapes[item] = (mesh, picture.sharedMaterial, Quaternion.FromToRotation(way, Vector3.forward), LogThick / thick, middle);
    }

    /// <summary>A round log 1 thick and 6 long, standing.</summary>
    private static Mesh Round
    {
        get
        {
            if (_round != null)
                return _round;
            const int edges = 12;
            var (places, corners) = (new List<Vector3>(), new List<int>());
            for (var i = 0; i < edges; i++)
            {
                var angle = i * Mathf.PI * 2f / edges;
                var side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) / 2f;
                places.Add(side + Vector3.down * 3f);
                places.Add(side + Vector3.up * 3f);
                var next = (i + 1) % edges;
                corners.AddRange(new[] { i * 2, i * 2 + 1, next * 2 + 1, i * 2, next * 2 + 1, next * 2 });
                if (i > 1)
                    corners.AddRange(new[] { 0, i * 2 - 2, i * 2, 1, i * 2 + 1, i * 2 - 1 });
            }

            _round = new Mesh { name = "Expanded log", hideFlags = HideFlags.HideAndDontSave };
            _round.vertices = places.ToArray();
            _round.triangles = corners.ToArray();
            _round.uv = places.Select(p => new Vector2(p.x + p.z, p.y)).ToArray();
            _round.RecalculateNormals();
            _round.RecalculateTangents();
            _round.RecalculateBounds();
            return _round;
        }
    }
}
