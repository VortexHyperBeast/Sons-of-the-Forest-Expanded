using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Ai.Vail;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// The dark cloth of allies on both upper arms, on every PC, with one bright colour per tribe. The game uses bodies again for others,
/// so whoever wears one is checked all the time and the cloth is taken off when he is somebody else.
/// </summary>
internal static class Cloth
{
    private const float LookEvery = 0.5f;
    internal const int Tries = 10;
    private const float Thin = 0.062f, Thick = 0.092f; // Metres from the middle of the arm.
    private const float AlongArm = 0.42f;

    // One per tribe, apart from each other and from the colours of the map.
    private static readonly Color[] Bright =
    {
        new(0.9f, 0.12f, 0.08f), new(0.95f, 0.62f, 0.05f), new(0.1f, 0.62f, 0.75f), new(0.85f, 0.85f, 0.78f), new(0.55f, 0.75f, 0.1f), new(0.75f, 0.2f, 0.65f),
    };

    private sealed class Worn
    {
        public VailActor Actor;
        public int Id;
        public int Tribe;
        public readonly List<GameObject> Bands = new();
    }

    private static readonly Dictionary<IntPtr, Worn> All = new();
    private static readonly Dictionary<IntPtr, int> WithoutArms = new(); // How often none were found: a body can still be loading.
    private static readonly Material[] Stripes = new Material[TribeBook.Most];
    private static Mesh _mesh;
    private static Material _dark;
    private static float _nextLook;
    private static string _readNews;
    private static Dictionary<string, int> _news = new();

    public static int Count => All.Count;

    public static bool Wears(VailActor actor) => All.Count > 0 && actor != null && All.TryGetValue(actor.Pointer, out var worn) && worn.Id == actor.UniqueId;

    public static void Reset()
    {
        foreach (var worn in All.Values)
            TakeOff(worn);
        All.Clear();
        WithoutArms.Clear();
        _news = new Dictionary<string, int>();
        _readNews = null;
        _nextLook = 0f;
    }

    /// <summary>While loading, so that the first ally does not make a long frame.</summary>
    public static void Prepare()
    {
        MeshOf();
        for (var tribe = 0; tribe < Stripes.Length; tribe++)
            StripeOf(tribe);
    }

    /// <param name="news">Who wears one, from the host. Only guests need it.</param>
    public static void Update(float now, string news)
    {
        if (now < _nextLook)
            return;
        _nextLook = now + LookEvery;
        foreach (var (body, worn) in All.ToList())
        {
            if (worn.Actor != null && worn.Actor.isActiveAndEnabled && worn.Actor.UniqueId == worn.Id && TribeOf(worn.Actor) == worn.Tribe)
                continue;
            TakeOff(worn);
            All.Remove(body);
        }

        if (news != _readNews)
            (_readNews, _news) = (news, PeaceNews.Cloths(news));
        if (BoltNetwork.isClient ? _news.Count == 0 : !Peace.HasAllies)
            return;
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || actor.ClassId != VailActorClassId.Cannibal || All.ContainsKey(actor.Pointer) || WithoutArms.GetValueOrDefault(actor.Pointer) >= Tries)
                continue;
            if (TribeOf(actor) is { } tribe)
            {
                PutOn(actor, tribe);
                return; // One in each round is quick enough.
            }
        }
    }

    private static int? TribeOf(VailActor actor)
    {
        if (!BoltNetwork.isClient)
            return Peace.ClothOf(actor);
        return _news.TryGetValue(Wild.NetOf(actor), out var tribe) ? tribe : null;
    }

    private static void PutOn(VailActor actor, int tribe)
    {
        var worn = new Worn { Actor = actor, Id = actor.UniqueId, Tribe = tribe };
        worn.Bands.AddRange(Bands(actor._animator, actor.transform, tribe, GunRules.IsBig(actor.TypeId.ToString()) ? Thick : Thin));
        if (worn.Bands.Count == 0)
        {
            if ((WithoutArms[actor.Pointer] = WithoutArms.GetValueOrDefault(actor.Pointer) + 1) >= Tries)
                CoreLog.Fail($"peace: no arms found on {actor.TypeId}, he wears no cloth");
            return;
        }

        All[actor.Pointer] = worn;
    }

    /// <summary>One on each upper arm, none when the body has no such bones.</summary>
    /// <param name="layer">Null: the one of the arm.</param>
    internal static IEnumerable<GameObject> Bands(Animator animator, Transform body, int tribe, float size, int? layer = null)
    {
        var bands = new List<GameObject>();
        foreach (var left in new[] { true, false })
        {
            var upper = Bone(animator, left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm, left ? "LeftArm" : "RightArm") ?? Hittable(body, left ? "leftArmCollision" : "rightArmCollision");
            var lower = Bone(animator, left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, left ? "LeftForeArm" : "RightForeArm") ?? Hittable(body, left ? "leftLowerArmCollision" : "rightLowerArmCollision");
            if (upper == null || lower == null)
                continue;
            var band = new GameObject("ExpandedCloth") { layer = layer ?? upper.gameObject.layer };
            band.AddComponent<MeshFilter>().sharedMesh = MeshOf();
            band.AddComponent<MeshRenderer>().sharedMaterials = new Il2CppReferenceArray<Material>(new[] { DarkOf(), StripeOf(tribe) });
            var along = lower.position - upper.position;
            // The knot is on the outside, and the loose ends hang towards the elbow.
            var outside = upper.position - body.position;
            outside.y = 0f;
            var place = band.transform;
            place.position = upper.position + along * AlongArm;
            place.rotation = Quaternion.LookRotation(Vector3.Cross(outside, -along), -along);
            place.localScale = Vector3.one * size;
            place.SetParent(upper, true);
            bands.Add(band);
        }

        return bands;
    }

    private static void TakeOff(Worn worn)
    {
        foreach (var band in worn.Bands.Where(b => b != null))
            UnityEngine.Object.Destroy(band);
    }

    internal static Transform Bone(Animator animator, HumanBodyBones bone, string name)
    {
        if (animator == null)
            return null;
        var found = animator.isHuman ? animator.GetBoneTransform(bone) : null;
        if (found != null)
            return found;
        foreach (var part in animator.GetComponentsInChildren<Transform>(true))
        {
            if (part.name.EndsWith(name, StringComparison.OrdinalIgnoreCase))
                return part;
        }

        return null;
    }

    /// <summary>
    /// The people have no names for their bones that we know (seen in the game: none of the usual ones is there), but the parts one can hit have, and those move with the bones.
    /// </summary>
    /// <param name="part">As in the game: "BodyCollision", "leftArmCollision", "leftLowerArmCollision".</param>
    internal static Transform Hittable(Component body, string part) =>
        body.GetComponentsInChildren<Sons.Weapon.DamageNode>(true).FirstOrDefault(n => n != null && n.gameObject.name.Equals(part, StringComparison.OrdinalIgnoreCase))?.transform;

    private static Mesh MeshOf()
    {
        if (_mesh != null)
            return _mesh;
        return _mesh = Build("ExpandedCloth", ClothShape.Make());
    }

    /// <summary>The first material is for the dark parts, the second for the bright ones.</summary>
    internal static Mesh Build(string name, ClothShape.Shape shape)
    {
        var points = new Il2CppStructArray<Vector3>(shape.Points.Length / 3);
        for (var i = 0; i < points.Length; i++)
            points[i] = new Vector3(shape.Points[i * 3], shape.Points[i * 3 + 1], shape.Points[i * 3 + 2]);
        var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave, subMeshCount = 2 };
        mesh.vertices = points;
        mesh.uv = new Il2CppStructArray<Vector2>(points.Length);
        mesh.SetTriangles(new Il2CppStructArray<int>(shape.Dark), 0);
        mesh.SetTriangles(new Il2CppStructArray<int>(shape.Bright), 1);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    internal static Material Plain(string name, Color color)
    {
        var material = new Material(Shader.Find("HDRP/Lit")) { name = name, hideFlags = HideFlags.HideAndDontSave };
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", 0.1f);
        material.SetFloat("_Metallic", 0f);
        return material;
    }

    private static Material DarkOf() => _dark != null ? _dark : _dark = Plain("ExpandedClothDark", new Color(0.025f, 0.025f, 0.035f));

    private static Material StripeOf(int tribe) => Stripes[tribe] != null ? Stripes[tribe] : Stripes[tribe] = Plain($"ExpandedClothStripe{tribe}", Bright[tribe]);

    /// <summary>For tests: who wears it, and whether it can be seen.</summary>
    public static string Describe() => All.Count == 0 ? "nobody wears the cloth" : string.Join(", ", All.Values.Where(w => w.Actor != null).Select(w =>
        FormattableString.Invariant($"{w.Actor.TypeId} {w.Id}: {w.Bands.Count} bands of tribe {w.Tribe}, {w.Bands.Count(b => b != null && b.activeInHierarchy && b.GetComponent<MeshRenderer>().isVisible)} seen now, size {(w.Bands[0] == null ? 0f : w.Bands[0].transform.lossyScale.x):0.000}")));
}
