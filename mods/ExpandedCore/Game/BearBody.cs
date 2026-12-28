using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Ai.Vail;
using Sons.Gameplay;
using SonsSdk;
using UnityEngine;
using UnityEngine.Rendering;

namespace ExpandedCore;

/// <summary>
/// How a bear looks and sounds, on every PC. It uses the bones and movements of the game's moose, but the shape, the fur, the voice,
/// rising up and the blow of the paw are our own (made by tools/bear). All of it is taken off again when the game uses the body for a moose.
/// </summary>
internal static class BearBody
{
    private const float LookEvery = 0.5f;
    private const float TuftsWithin = 45f;
    private const float HeardWithin = 140f;
    private const int MaterialStep = 6; // Needs a material of the world.

    // Degrees at the highest point.
    private const float Up = 57f;
    private const float LegsHang = 32f;
    private const float NeckBends = 29f;
    private const float JawOpens = 27f;

    private static readonly string[] Sounds = { "bear-roar", "bear-growl", "bear-snarl" };

    /// <summary>All of them are the game's normal kind of material, so they take a picture of ours. The first one that is loaded is copied.</summary>
    private static readonly string[] Materials = { "DeerArmor", "MooseSkinnedHeadRemoved" };

    public static readonly Type[] GameTypes = { typeof(SkinnedMeshRenderer), typeof(Mesh), typeof(Material), typeof(Texture2D), typeof(ImageConversion), typeof(BoneWeight), typeof(GatherablePickup) };

    private sealed class Bone
    {
        public Transform Is;
        public Quaternion Written;
        public Quaternion Before;
    }

    private sealed class Worn
    {
        public VailActor Actor;
        public int Id;
        public GameObject Ours;
        public SkinnedMeshRenderer Fur;
        public List<Renderer> Hidden;
        public Bone Spine, Neck, Jaw;
        public readonly Bone[] Rear = new Bone[2], Upper = new Bone[2], Lower = new Bone[2]; // Left, right.
        public Bone[] All;
        public Sons.Utils.RandomRange Hides;
        public (int Least, int Most) Before;
        public bool Near = true;
        public bool Skinned;
        public BearAct Act;
        public float ActAt;
        public int Side;
        public bool Posed;
    }

    private static readonly Dictionary<IntPtr, Worn> All = new();
    private static readonly List<Worn> Gone = new();
    private static Task<BearShape> _reads;
    private static BearShape _shape;
    private static Mesh _mesh;
    private static Texture2D _colour, _bumps, _mask;
    private static Material _fur, _bare;
    private static int _step;
    private static float _nextLook;

    public static int Count => All.Count;

    /// <summary>At the start of the mod: reading takes a while, and nobody has to wait for it.</summary>
    public static void Read()
    {
        if (_step == 0)
            Load();
    }

    /// <summary>On the loading screen, where long frames do not matter. What fails here is tried again and reported by <see cref="Bears"/>.</summary>
    public static void LoadAhead()
    {
        try
        {
            _reads?.Wait();
            while (_step is > 0 and < MaterialStep)
                Load();
        }
        catch (Exception e)
        {
            CoreLog.Info($"bears: not loaded ahead: {e.Message}");
        }
    }

    /// <summary>A little in each frame. True when a bear can be shown.</summary>
    public static bool Load()
    {
        switch (_step)
        {
            case 0:
                _reads = Task.Run(() =>
                {
                    using var file = Open("bear.bin");
                    return BearShape.Read(file);
                });
                break;
            case 1:
                if (!_reads.IsCompleted)
                    return false;
                _shape = _reads.Result; // Throws what went wrong.
                break;
            case 2:
                _mesh = Make(_shape);
                CoreLog.Info($"bears: shape with {_shape.Count} points, {_shape.Body.Length / 3} + {_shape.Tufts.Length / 3} triangles is made");
                _shape.Points = _shape.Normals = _shape.Uv = null;
                break;
            case 3:
                _colour = Picture("bear-colour.jpg", false);
                break;
            case 4:
                _bumps = Picture("bear-bumps.jpg", true);
                break;
            case 5:
                // Red: metal, green: light in corners, alpha: how smooth. Fur is dull.
                _mask = Keep(new Texture2D(4, 4, TextureFormat.RGBA32, false, true));
                for (var i = 0; i < 16; i++)
                    _mask.SetPixel(i % 4, i / 4, new Color(0f, 1f, 0f, 0.24f));
                _mask.Apply();
                foreach (var name in Sounds)
                {
                    if (SoundTools.GetSound(name) == null)
                        SoundTools.RegisterSound(name, Bytes(name + ".wav"), true);
                }

                break;
            case MaterialStep:
                (_fur, _bare) = (Fur(Color.white), Fur(new Color(0.62f, 0.2f, 0.16f)));
                break;
            default:
                // Materials can be gone with the last world.
                if (_fur != null && _mesh != null)
                    return true;
                _step = MaterialStep;
                return false;
        }

        _step++;
        return false;
    }

    private static Stream Open(string name) => typeof(BearBody).Assembly.GetManifestResourceStream($"Bear.{name}") ?? throw new FileNotFoundException(name);

    private static byte[] Bytes(string name)
    {
        using var file = Open(name);
        using var memory = new MemoryStream();
        file.CopyTo(memory);
        return memory.ToArray();
    }

    /// <summary>Otherwise it is thrown away with the world.</summary>
    private static T Keep<T>(T thing) where T : UnityEngine.Object
    {
        thing.hideFlags = HideFlags.HideAndDontSave;
        return thing;
    }

    private static Texture2D Picture(string name, bool numbers)
    {
        var picture = Keep(new Texture2D(2, 2, TextureFormat.RGB24, true, numbers));
        if (!ImageConversion.LoadImage(picture, new Il2CppStructArray<byte>(Bytes(name)), true))
            throw new InvalidDataException(name);
        picture.wrapMode = TextureWrapMode.Clamp;
        picture.anisoLevel = 4;
        return picture;
    }

    private static Mesh Make(BearShape shape)
    {
        var mesh = Keep(new Mesh { name = "Expanded bear", indexFormat = IndexFormat.UInt32 });
        var count = shape.Count;
        var (points, normals, uv, weights) = (new Vector3[count], new Vector3[count], new Vector2[count], new BoneWeight[count]);
        for (var i = 0; i < count; i++)
        {
            points[i] = new Vector3(shape.Points[i * 3], shape.Points[i * 3 + 1], shape.Points[i * 3 + 2]);
            normals[i] = new Vector3(shape.Normals[i * 3], shape.Normals[i * 3 + 1], shape.Normals[i * 3 + 2]).normalized;
            uv[i] = new Vector2(shape.Uv[i * 2], shape.Uv[i * 2 + 1]);
            var (b, w) = (shape.BoneOf, shape.Weights);
            var all = (float)(w[i * 4] + w[i * 4 + 1] + w[i * 4 + 2] + w[i * 4 + 3]);
            weights[i] = new BoneWeight
            {
                boneIndex0 = b[i * 4], boneIndex1 = b[i * 4 + 1], boneIndex2 = b[i * 4 + 2], boneIndex3 = b[i * 4 + 3],
                weight0 = w[i * 4] / all, weight1 = w[i * 4 + 1] / all, weight2 = w[i * 4 + 2] / all, weight3 = w[i * 4 + 3] / all,
            };
        }

        var poses = new Matrix4x4[shape.Bones.Length];
        for (var i = 0; i < poses.Length; i++)
        {
            for (var k = 0; k < 16; k++)
                poses[i][k / 4, k % 4] = shape.Inverse[i][k];
        }

        mesh.SetVertices(new Il2CppStructArray<Vector3>(points));
        mesh.SetNormals(new Il2CppStructArray<Vector3>(normals));
        mesh.SetUVs(0, new Il2CppStructArray<Vector2>(uv));
        mesh.boneWeights = new Il2CppStructArray<BoneWeight>(weights);
        mesh.bindposes = new Il2CppStructArray<Matrix4x4>(poses);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(new Il2CppStructArray<int>(shape.Body), 0);
        mesh.SetTriangles(new Il2CppStructArray<int>(shape.Tufts), 1);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Material Fur(Color colour)
    {
        var loaded = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Material>());
        Material from = null;
        var best = Materials.Length;
        foreach (var thing in loaded)
        {
            var place = thing == null ? -1 : Array.IndexOf(Materials, thing.name);
            if (place >= 0 && place < best)
                (from, best) = (thing.Cast<Material>(), place);
        }

        if (from == null)
            throw new InvalidOperationException("no material of the game to begin with");
        var fur = Keep(new Material(from) { name = "Expanded bear" });
        fur.SetTexture("_BaseColorMap", _colour);
        fur.SetTexture("_NormalMap", _bumps);
        fur.SetTexture("_MaskMap", _mask);
        fur.SetTextureScale("_BaseColorMap", Vector2.one);
        fur.SetTextureOffset("_BaseColorMap", Vector2.zero);
        fur.SetColor("_BaseColor", colour);
        fur.SetFloat("_NormalScale", 1f);
        return fur;
    }

    // ---- on and off ----

    public static bool IsWorn(VailActor actor) => All.TryGetValue(actor.Pointer, out var worn) && worn.Id == actor.UniqueId;

    /// <returns>False when this body cannot be a bear.</returns>
    public static bool PutOn(VailActor actor)
    {
        if (All.TryGetValue(actor.Pointer, out var old))
        {
            if (old.Id == actor.UniqueId)
                return true;
            TakeOff(old);
        }

        var theirs = actor.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        var bones = new Dictionary<string, Transform>();
        var layer = actor.gameObject.layer;
        foreach (var one in theirs)
        {
            if (one == null || one.bones == null)
                continue;
            if (one.sharedMesh != null && one.enabled)
                layer = one.gameObject.layer;
            foreach (var bone in one.bones)
            {
                if (bone != null)
                    bones[Short(bone.name)] = bone;
            }
        }

        var mine = new Il2CppReferenceArray<Transform>(_shape.Bones.Length);
        for (var i = 0; i < _shape.Bones.Length; i++)
        {
            if (!bones.TryGetValue(_shape.Bones[i], out var bone))
            {
                CoreLog.Fail($"bears: this moose has no bone {_shape.Bones[i]}");
                return false;
            }

            mine[i] = bone;
        }

        // Some bones carry no skin of the moose, such as the jaw.
        foreach (var part in bones["C_spine0_SC"].GetComponentsInChildren<Transform>(true))
            bones.TryAdd(Short(part.name), part);
        Bone Find(string name) => bones.TryGetValue(name, out var bone) ? new Bone { Is = bone } : null;

        var worn = new Worn { Actor = actor, Id = actor.UniqueId, Hidden = new List<Renderer>(), Ours = new GameObject("Expanded bear") };
        All[actor.Pointer] = worn;
        worn.Ours.layer = layer;
        worn.Ours.transform.SetParent(actor.transform, false);
        var fur = worn.Fur = worn.Ours.AddComponent<SkinnedMeshRenderer>();
        fur.sharedMesh = _mesh;
        fur.bones = mine;
        fur.rootBone = bones["C_spine0_SC"];
        // Around the hips, wide enough for a bear that stands.
        fur.localBounds = new Bounds(Vector3.zero, Vector3.one * 5f);
        fur.shadowCastingMode = ShadowCastingMode.On;
        Wear(worn, true, false);
        foreach (var one in actor.GetComponentsInChildren<Renderer>(true))
        {
            // Not the game's particles, such as blood.
            if (one == null || one.forceRenderingOff || one.gameObject == worn.Ours || (one.TryCast<SkinnedMeshRenderer>() == null && one.TryCast<MeshRenderer>() == null))
                continue;
            one.forceRenderingOff = true;
            worn.Hidden.Add(one);
        }

        (worn.Spine, worn.Neck, worn.Jaw) = (Find("C_spine0_SC"), Find("C_neck0_SC"), Find("c_jaw_SC"));
        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? "L" : "R";
            (worn.Rear[i], worn.Upper[i], worn.Lower[i]) = (Find($"{side}_rearLegBlend00_SC"), Find($"{side}_fwdLegBlend00_SC"), Find($"{side}_fwdLegBlend01_SC"));
        }

        worn.All = new[] { worn.Spine, worn.Neck, worn.Jaw, worn.Rear[0], worn.Rear[1], worn.Upper[0], worn.Upper[1], worn.Lower[0], worn.Lower[1] }.Where(b => b != null).ToArray();
        var pickup = actor._skinningPickup == null ? null : actor._skinningPickup.GetComponentInChildren<GatherablePickup>(true);
        worn.Hides = pickup == null ? null : pickup._amount;
        if (worn.Hides != null)
        {
            worn.Before = (worn.Hides._min, worn.Hides._max);
            (worn.Hides._min, worn.Hides._max) = (BearRules.HidesLeast, BearRules.HidesMost);
        }

        return true;
    }

    /// <summary>"moose_RIG_ref:C_spine0_SC" without what stands in front.</summary>
    private static string Short(string name) => name[(name.LastIndexOf(':') + 1)..];

    private static void Wear(Worn worn, bool near, bool skinned)
    {
        (worn.Near, worn.Skinned) = (near, skinned);
        // With one material only the first part of the shape is drawn: from far away nobody sees the tufts.
        worn.Fur.sharedMaterials = skinned ? new Il2CppReferenceArray<Material>(new[] { _bare }) : new Il2CppReferenceArray<Material>(near ? new[] { _fur, _fur } : new[] { _fur });
    }

    public static void TakeOff(VailActor actor)
    {
        if (All.TryGetValue(actor.Pointer, out var worn))
            TakeOff(worn);
    }

    private static void TakeOff(Worn worn)
    {
        foreach (var key in All.Where(p => p.Value == worn).Select(p => p.Key).ToList())
            All.Remove(key);
        if (worn.Ours != null)
            UnityEngine.Object.Destroy(worn.Ours);
        foreach (var one in worn.Hidden)
        {
            if (one != null)
                one.forceRenderingOff = false;
        }

        if (worn.Hides != null)
            (worn.Hides._min, worn.Hides._max) = worn.Before;
    }

    /// <param name="world">False when the bodies are gone with the world.</param>
    public static void Reset(bool world)
    {
        if (world)
        {
            foreach (var worn in All.Values.ToList())
                TakeOff(worn);
        }

        All.Clear();
        _nextLook = 0f;
    }

    // ---- what it does ----

    public static void Do(VailActor actor, BearAct act, int number, float now)
    {
        if (!All.TryGetValue(actor.Pointer, out var worn) || act == BearAct.None)
            return;
        (worn.Act, worn.ActAt, worn.Side) = (act, now, number % 2);
        var place = (worn.Neck?.Is ?? actor.transform).position;
        var eyes = Camera.main;
        if (eyes == null || Vector3.Distance(eyes.transform.position, place) > HeardWithin)
            return;
        var sound = act switch { BearAct.Roars => Sounds[0], BearAct.Swipes => Sounds[2], _ => Sounds[1] };
        SoundTools.PlaySound(sound, place, HeardWithin, SoundTools.SfxVolume * (act == BearAct.Growls ? 0.6f : 1f), 0.94f + 0.03f * (number * 7 % 5));
    }

    /// <summary>After the animations of this frame.</summary>
    public static void Pose(float now)
    {
        if (All.Count == 0)
            return;
        var looks = now >= _nextLook;
        if (looks)
            _nextLook = now + LookEvery;
        var eyes = looks ? Camera.main : null;
        foreach (var worn in All.Values)
        {
            if (!Wild.HasBody(worn.Actor, worn.Id) || worn.Ours == null)
            {
                Gone.Add(worn);
                continue;
            }

            if (looks)
                Look(worn, eyes);
            if (worn.Act != BearAct.None || worn.Posed)
                Pose(worn, now - worn.ActAt);
        }

        if (Gone.Count == 0)
            return;
        foreach (var worn in Gone)
            TakeOff(worn);
        Gone.Clear();
    }

    private static void Look(Worn worn, Camera eyes)
    {
        var near = eyes == null || Vector3.Distance(eyes.transform.position, worn.Actor.transform.position) < TuftsWithin;
        var skinned = worn.Skinned || (worn.Actor.IsDead() && worn.Hidden.Any(h => h != null && h.enabled && h.gameObject.activeInHierarchy && h.sharedMaterial != null && h.sharedMaterial.name.Contains("Skinned")));
        if (near != worn.Near || skinned != worn.Skinned)
            Wear(worn, near, skinned);
    }

    private static void Pose(Worn worn, float time)
    {
        // The game does not move the bones of somebody nobody sees: what was added last time must not be added again.
        if (worn.Posed)
        {
            foreach (var bone in worn.All)
            {
                if (bone.Is.localRotation == bone.Written)
                    bone.Is.localRotation = bone.Before;
            }
        }

        worn.Posed = false;
        var up = BearRules.Rises(worn.Act, time);
        if (worn.Act is BearAct.None or BearAct.Growls || worn.Actor.IsDead() || time > 0.5f && up <= 0f)
        {
            worn.Act = BearAct.None;
            return;
        }

        foreach (var bone in worn.All)
            bone.Before = bone.Is.localRotation;
        var (right, above) = (worn.Actor.transform.right, Vector3.up);
        void Turn(Bone bone, Vector3 around, float degrees) => bone?.Is.Rotate(around, degrees, Space.World);
        Turn(worn.Spine, right, -Up * up);
        for (var i = 0; i < 2; i++)
        {
            Turn(worn.Rear[i], right, Up * up); // The feet stay where they are.
            Turn(worn.Upper[i], right, LegsHang * up);
            Turn(worn.Lower[i], right, -NeckBends * up);
        }

        Turn(worn.Neck, right, NeckBends * up);
        if (worn.Act == BearAct.Roars)
        {
            Turn(worn.Jaw, right, JawOpens * up * (0.85f + 0.15f * Mathf.Sin(time * 31f)));
        }
        else
        {
            var paw = BearRules.Paw(time);
            var much = up / BearRules.SwipeRises;
            Turn(worn.Upper[worn.Side], right, -(43f + 37f * paw) * much);
            Turn(worn.Upper[worn.Side], above, (worn.Side == 1 ? 29f : -29f) * paw * much);
            Turn(worn.Jaw, right, 15f * much);
        }

        foreach (var bone in worn.All)
            bone.Written = bone.Is.localRotation;
        worn.Posed = true;
    }

    // ---- tests ----

    /// <summary>What a player would see, without a picture.</summary>
    public static (bool Good, string Text) Check(VailActor actor)
    {
        if (!All.TryGetValue(actor.Pointer, out var worn) || worn.Fur == null)
            return (false, "looks like a moose");
        var size = worn.Fur.bounds.size;
        var moose = worn.Hidden.Count(h => h != null && !h.forceRenderingOff);
        var head = worn.Neck == null ? 0f : worn.Neck.Is.position.y - actor.transform.position.y;
        return (moose == 0 && worn.Hidden.Count > 0 && worn.Fur.enabled && worn.Fur.sharedMesh != null && worn.Hides != null && worn.Hides._min == BearRules.HidesLeast,
            FormattableString.Invariant($"bear on {worn.Hidden.Count} hidden parts, {moose} of the moose seen, {worn.Fur.sharedMaterials.Length} materials of {_fur.shader.name}, neck {head:0.00} m high, box {size.x:0.0} {size.y:0.0} {size.z:0.0}, seen now {worn.Fur.isVisible}, hides {worn.Hides?._min} to {worn.Hides?._max}"));
    }
}
