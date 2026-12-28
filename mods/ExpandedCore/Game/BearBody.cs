using Endnight.Environment;
using Endnight.Utilities;
using FMODCustom;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Ai.Vail;
using Sons.Gameplay;
using SonsSdk;
using UnityEngine;
using UnityEngine.Rendering;

namespace ExpandedCore;

/// <summary>
/// How a bear looks, moves and sounds, on every PC. The game's moose is still there, but nobody sees it: it finds the way and is what
/// weapons hit. In its place stands a bear of our own (its model comes in with tools/bear), and <see cref="BearMotion"/> moves it in every frame.
/// All of it is taken off again when the game uses the body for a moose.
/// </summary>
internal static class BearBody
{
    private const float LookEvery = 0.5f;
    private const float HeardWithin = 140f;
    private const float HeardFull = 6f;
    private const float ActLasts = BearRules.RoarSeconds;
    private const float PostureEvery = 0.2f;
    private const float AngrySeconds = 12f;
    private const float SeesWithin = 30f;
    private const float Unseen = 0.3f; // Seconds after which it starts anew.
    private const float Climbs = 0.6f;

    // What the moose does for the weapons that should hit a bear that stands up. Degrees at the highest point.
    private const float Up = 57f;
    private const float LegsHang = 32f;
    private const float NeckBends = 29f;
    private const float JawOpens = 27f;

    private static readonly string[] Sounds = { "bear-roar", "bear-growl", "bear-snarl" };
    private static string _folder;
    private static string _mute; // Why nobody hears them.
    private static int _played;

    /// <summary>All of them are the game's normal kind of material, so they take a picture of ours. The first one that is loaded is copied.</summary>
    private static readonly string[] Materials = { "DeerArmor", "MooseSkinnedHeadRemoved" };

    private static readonly Dictionary<int, BearPosture> Postures = new()
    {
        [Animator.StringToHash("Base Layer.Eat.IdleToEating")] = BearPosture.Eats,
        [Animator.StringToHash("Base Layer.Eat.EatLoop")] = BearPosture.Eats,
        [Animator.StringToHash("Base Layer.Drink.IdleToDrink")] = BearPosture.Eats,
        [Animator.StringToHash("Base Layer.Drink.DrinkLoop")] = BearPosture.Eats,
        [Animator.StringToHash("Base Layer.Sitting.toSitIdle")] = BearPosture.Lies,
        [Animator.StringToHash("Base Layer.Sitting.Sleep")] = BearPosture.Lies,
    };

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
        public BearLook Look;
        public Model Model;
        public Transform[] Parts;
        public BearMotion Motion;
        public Transform Root; // Of the moose: where it is and which way it looks.
        public AnimatorCullingMode Culled;
        public BearPosture Posture;
        public float PostureAt;
        public float ShownAt = float.NegativeInfinity;
        public Transform Angry; // At this one.
        public float Terrain, Height;
        public Bone Spine, Neck, Jaw;
        public readonly Bone[] Rear = new Bone[2], Upper = new Bone[2], Lower = new Bone[2]; // Left, right.
        public Bone[] All;
        public Sons.Utils.RandomRange Hides;
        public (int Least, int Most) Before;
        public bool Skinned;
        public BearAct Act;
        public float ActAt;
        public int Side;
        public bool Posed;
    }

    /// <summary>One of the shapes, for all bears that have it.</summary>
    private sealed class Model
    {
        public string Name;
        public BearShape Shape;
        public Mesh Mesh;
        public Texture2D Colour, Bumps;
        public Vector3 Stretch;
    }

    private static readonly Dictionary<IntPtr, Worn> All = new();
    private static readonly List<Worn> Gone = new();
    private static readonly Dictionary<string, Model> Models = BearLook.All.Select(l => l.File).Distinct().ToDictionary(f => f, f => new Model { Name = f });
    private static readonly Dictionary<(BearLook Look, bool Skinned), Material> Furs = new();
    private static Task _reads;
    private static BearMoves _moves;
    private static Texture2D _mask;
    private static readonly List<Action> Steps = new();
    private static int _step;
    private static float _nextLook;

    public static int Count => All.Count;

    /// <summary>At the start of the mod: reading takes a while, and nobody has to wait for it.</summary>
    public static void Read(string folder)
    {
        _folder = Path.Combine(folder, "sounds");
        if (_step == 0)
            Load();
    }

    /// <summary>On the loading screen, where long frames do not matter. What fails here is tried again and reported by <see cref="Bears"/>.</summary>
    public static void LoadAhead()
    {
        try
        {
            _reads?.Wait();
            while (_step > 0 && _step <= Steps.Count)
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
        if (_step == 0)
        {
            _reads = Task.Run(() =>
            {
                using var moves = Open("bear-moves.bin");
                _moves = BearMoves.Read(moves);
                foreach (var model in Models.Values)
                {
                    using var file = Open(model.Name + ".bin");
                    model.Shape = BearShape.Read(file);
                    if (!model.Shape.Bones.SequenceEqual(_moves.Bones))
                        throw new InvalidDataException($"{model.Name} has other bones");
                }

                WriteSounds();
            });
            Steps.Clear();
            foreach (var model in Models.Values)
            {
                Steps.Add(() =>
                {
                    model.Mesh = Make(model.Shape);
                    model.Stretch = new Vector3(model.Shape.Stretch[0], model.Shape.Stretch[1], model.Shape.Stretch[2]);
                    CoreLog.Info($"bears: {model.Name} with {model.Shape.Count} points, {model.Shape.Triangles.Length / 3} triangles is made");
                    model.Shape = null;
                });
                Steps.Add(() => model.Colour = Picture(model.Name + "-colour.jpg", false));
                Steps.Add(() => model.Bumps = Picture(model.Name + "-bumps.jpg", true));
            }

            Steps.Add(() =>
            {
                // Red: metal, green: light in corners, alpha: how smooth. Fur is dull.
                _mask = Keep(new Texture2D(4, 4, TextureFormat.RGBA32, false, true));
                for (var i = 0; i < 16; i++)
                    _mask.SetPixel(i % 4, i / 4, new Color(0f, 1f, 0f, 0.24f));
                _mask.Apply();
                RegisterSounds();
            });
            _step = 1;
            return false;
        }

        if (!_reads.IsCompleted)
            return false;
        if (_reads.IsFaulted)
            _reads.GetAwaiter().GetResult(); // Throws what went wrong.
        if (_step <= Steps.Count)
        {
            Steps[_step - 1]();
            _step++;
            return false;
        }

        // Needs a material of the world, and can be gone with the last one.
        var first = BearLook.All.FirstOrDefault(l => !Furs.TryGetValue((l, false), out var fur) || fur == null);
        if (first.File == null)
            return true;
        Furs[(first, false)] = Fur(Models[first.File], new Color(first.Red, first.Green, first.Blue));
        Furs[(first, true)] = Fur(Models[first.File], new Color(0.62f, 0.2f, 0.16f));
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

    /// <summary>The loader only takes sounds from files: what it is given from memory it does not play at a place.</summary>
    private static void WriteSounds()
    {
        try
        {
            Directory.CreateDirectory(_folder);
            foreach (var name in Sounds)
                File.WriteAllBytes(Path.Combine(_folder, name + ".wav"), Bytes(name + ".wav"));
        }
        catch (Exception e)
        {
            Mute($"not written: {e.Message}");
        }
    }

    private static void RegisterSounds()
    {
        try
        {
            foreach (var name in Sounds)
            {
                var sound = SoundTools.RegisterSound(name, Path.Combine(_folder, name + ".wav"), true);
                sound.getMode(out var mode);
                if (!mode.HasFlag(MODE._3D))
                    Mute($"{name} was not loaded");
            }
        }
        catch (Exception e)
        {
            Mute(e.Message);
        }
    }

    /// <summary>A bear without a voice still is a bear: this is written down once and is no error of the feature.</summary>
    private static void Mute(string why)
    {
        if (_mute != null)
            return;
        _mute = why;
        CoreLog.Fail($"bears: no sounds, {why}");
    }

    private static void Play(string sound, Vector3 place, float volume, float pitch)
    {
        if (_mute != null)
            return;
        try
        {
            var channel = SoundTools.PlaySound(SoundTools.GetSound(sound), Audio3dAttributes.FromPosition(place), MODE._3D_WORLDRELATIVE | MODE._3D_LINEARSQUAREROLLOFF, HeardWithin, volume, pitch);
            channel.set3DMinMaxDistance(HeardFull, HeardWithin);
            _played++;
        }
        catch (Exception e)
        {
            Mute(e.Message);
        }
    }

    /// <summary>For tests. Whether it sounds right only a person can tell.</summary>
    public static (bool Good, string Text) Heard() => (_mute == null && _played > 0, _mute == null ? $"{_played} sounds played" : $"no sounds, {_mute}");

    /// <summary>For tests: is a bear in the picture right now?</summary>
    public static (bool Good, string Text) Seen()
    {
        var eyes = Camera.main;
        var (good, text) = (false, "no bear near");
        foreach (var worn in All.Values)
        {
            if (eyes == null || worn.Fur == null || worn.Actor == null)
                continue;
            var middle = worn.Parts[worn.Motion.Hips].position;
            var at = eyes.WorldToViewportPoint(middle);
            var seen = worn.Fur.isVisible && worn.Fur.enabled && at.z > 0f && at.x is > 0f and < 1f && at.y is > 0f and < 1f;
            // The last line tells of a bear that is seen, if there is one.
            if (good && !seen)
                continue;
            (good, text) = (good || seen, FormattableString.Invariant($"{worn.Look.Name} bear {at.z:0.0} m away, at {at.x:0.00} {at.y:0.00} of the screen, drawn {worn.Fur.isVisible}, {worn.Motion.Doing}"));
        }

        return (good, text);
    }

    // ---- tests: does it move smoothly? ----

    private static readonly string[] Paws = { "LFLegDigit11", "RFLegDigit11", "LBLegDigit11", "RBLegDigit11" };
    private static List<BearFilm.Shot> _film;
    private static int _filmed;
    private static int[] _paws;

    public static void Film(int bear)
    {
        (_film, _filmed) = (bear == 0 ? _film : new List<BearFilm.Shot>(), bear);
        _paws ??= Paws.Select(n => Array.IndexOf(_moves.Bones, n)).ToArray();
    }

    public static (bool Good, string Text) Smooth() => _film == null ? (false, "nothing filmed") : BearFilm.Judge(_film);

    private static void Shoot(Worn worn, Vector3 place, float gap)
    {
        if (_film.Count >= 4000 || gap > 0.5f)
            return;
        var shot = new BearFilm.Shot { Seconds = gap, Place = Of(place), Does = worn.Motion.Doing, Paws = new System.Numerics.Vector3[_paws.Length] };
        for (var i = 0; i < _paws.Length; i++)
            shot.Paws[i] = Of(worn.Parts[_paws[i]].position);
        _film.Add(shot);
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
            poses[i] = Matrix4x4.identity;
            for (var k = 0; k < 12; k++)
                poses[i][k / 4, k % 4] = shape.Binds[i * 12 + k];
        }

        mesh.SetVertices(new Il2CppStructArray<Vector3>(points));
        mesh.SetNormals(new Il2CppStructArray<Vector3>(normals));
        mesh.SetUVs(0, new Il2CppStructArray<Vector2>(uv));
        mesh.boneWeights = new Il2CppStructArray<BoneWeight>(weights);
        mesh.bindposes = new Il2CppStructArray<Matrix4x4>(poses);
        mesh.SetTriangles(new Il2CppStructArray<int>(shape.Triangles), 0);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Material Fur(Model model, Color colour)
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
        fur.SetTexture("_BaseColorMap", model.Colour);
        fur.SetTexture("_NormalMap", model.Bumps);
        fur.SetTexture("_MaskMap", _mask);
        fur.SetTextureScale("_BaseColorMap", Vector2.one);
        fur.SetTextureOffset("_BaseColorMap", Vector2.zero);
        fur.SetTextureScale("_NormalMap", Vector2.one);
        fur.SetColor("_BaseColor", colour);
        fur.SetFloat("_NormalScale", 1f);
        return fur;
    }

    // ---- on and off ----

    public static bool IsWorn(VailActor actor) => All.TryGetValue(actor.Pointer, out var worn) && worn.Id == actor.UniqueId;

    /// <returns>False when this body cannot be a bear.</returns>
    public static bool PutOn(VailActor actor, int look)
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

        if (!bones.TryGetValue("C_spine0_SC", out var spine))
        {
            CoreLog.Fail("bears: this moose has no back");
            return false;
        }

        // Some bones carry no skin of the moose, such as the jaw.
        foreach (var part in spine.GetComponentsInChildren<Transform>(true))
            bones.TryAdd(Short(part.name), part);
        Bone Find(string name) => bones.TryGetValue(name, out var bone) ? new Bone { Is = bone } : null;

        var worn = new Worn { Actor = actor, Id = actor.UniqueId, Hidden = new List<Renderer>(), Ours = new GameObject("Expanded bear"), Look = BearLook.Of(look) };
        worn.Model = Models[worn.Look.File];
        All[actor.Pointer] = worn;
        worn.Ours.layer = layer;
        var size = BearLook.Scale * worn.Look.Size;
        worn.Ours.transform.localScale = worn.Model.Stretch * size;
        worn.Root = actor._animator.transform;
        var mine = new Il2CppReferenceArray<Transform>(_moves.Bones.Length);
        worn.Parts = new Transform[_moves.Bones.Length];
        for (var i = 0; i < worn.Parts.Length; i++)
        {
            var part = new GameObject(_moves.Bones[i]).transform;
            part.SetParent(worn.Ours.transform, false);
            mine[i] = worn.Parts[i] = part;
        }

        worn.Motion = new BearMotion(_moves, (x, z) => Ground(worn, x, z), size);
        // Nobody sees the moose any more, but its bones have to go on moving: weapons hit them.
        worn.Culled = actor._animator.cullingMode;
        actor._animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var fur = worn.Fur = worn.Ours.AddComponent<SkinnedMeshRenderer>();
        fur.sharedMesh = worn.Model.Mesh;
        fur.bones = mine;
        fur.rootBone = worn.Parts[worn.Motion.Hips];
        // Around the hips, wide enough for a bear that stands.
        fur.localBounds = new Bounds(Vector3.zero, Vector3.one * 4.5f);
        fur.shadowCastingMode = ShadowCastingMode.On;
        Wear(worn, false);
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

    private static void Wear(Worn worn, bool skinned)
    {
        worn.Skinned = skinned;
        worn.Fur.sharedMaterial = Furs[(worn.Look, skinned)];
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
        if (worn.Actor != null && worn.Actor._animator != null)
            worn.Actor._animator.cullingMode = worn.Culled;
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
        worn.Angry = Nearest(actor.transform.position);
        var place = (worn.Neck?.Is ?? actor.transform).position;
        var eyes = Camera.main;
        if (eyes == null || Vector3.Distance(eyes.transform.position, place) > HeardWithin)
            return;
        var sound = act switch { BearAct.Roars => Sounds[0], BearAct.Swipes or BearAct.Flinches => Sounds[2], _ => Sounds[1] };
        Play(sound, place, SoundTools.SfxVolume * (act == BearAct.Growls ? 0.6f : 1f), 0.94f + 0.03f * (number * 7 % 5));
    }

    public static bool Any => All.Count > 0;

    /// <summary>After the animations of this frame.</summary>
    public static void Pose(float now)
    {
        if (All.Count == 0)
            return;
        var looks = now >= _nextLook;
        if (looks)
            _nextLook = now + LookEvery;
        foreach (var worn in All.Values)
        {
            if (!Wild.HasBody(worn.Actor, worn.Id) || worn.Ours == null)
            {
                Gone.Add(worn);
                continue;
            }

            if (looks)
                Look(worn);
            Show(worn, now);
            if (worn.Act != BearAct.None || worn.Posed)
                Pose(worn, now - worn.ActAt);
        }

        if (Gone.Count == 0)
            return;
        foreach (var worn in Gone)
            TakeOff(worn);
        Gone.Clear();
    }

    private static void Look(Worn worn)
    {
        if (!worn.Skinned && worn.Actor.IsDead() && worn.Hidden.Any(h => h != null && h.enabled && h.gameObject.activeInHierarchy && h.sharedMaterial != null && h.sharedMaterial.name.Contains("Skinned")))
            Wear(worn, true);
    }

    /// <summary>Our bear, in this frame.</summary>
    private static void Show(Worn worn, float now)
    {
        // The shadow counts too. Whoever comes into view stands there for one frame at most.
        var gap = now - worn.ShownAt;
        var (place, turn) = (worn.Root.position, worn.Root.eulerAngles.y);
        if (!worn.Fur.isVisible && gap < Unseen)
            return;
        if (gap > Unseen)
            worn.Motion.Restart();
        if (now - worn.PostureAt > PostureEvery)
        {
            worn.PostureAt = now;
            worn.Posture = worn.Actor.IsDead() ? BearPosture.Dead : Postures.GetValueOrDefault(worn.Actor._animator.GetCurrentAnimatorStateInfo(0).fullPathHash, BearPosture.Up);
            if (now - worn.ActAt > AngrySeconds)
                worn.Angry = null;
        }

        var frame = new BearFrame
        {
            Place = Of(place), Yaw = turn * Mathf.Deg2Rad, Act = worn.Act, ActSeconds = now - worn.ActAt, Posture = worn.Posture,
            Side = worn.Side == 0 ? -1 : 1,
            LooksAt = worn.Angry == null ? null : Of(worn.Angry.position + Vector3.up),
        };
        worn.Terrain = TerrainUtilities.GetTerrainHeight(place);
        worn.Height = place.y;
        worn.Motion.Step(frame, gap > Unseen ? 0.016f : gap);
        worn.ShownAt = now;
        var stands = worn.Motion.Stands;
        worn.Ours.transform.SetPositionAndRotation(place, new Quaternion(stands.X, stands.Y, stands.Z, stands.W));
        for (var i = 0; i < worn.Parts.Length; i++)
        {
            var (at, way) = (worn.Motion.Places[i], worn.Motion.Turns[i]);
            worn.Parts[i].SetLocalPositionAndRotation(new Vector3(at.X, at.Y, at.Z), new Quaternion(way.X, way.Y, way.Z, way.W));
        }

        if (_filmed != 0 && worn.Id == _filmed)
            Shoot(worn, place, gap);
    }

    private static System.Numerics.Vector3 Of(Vector3 v) => new(v.x, v.y, v.z);

    /// <summary>The ground near a bear. On a floor or a rock the slope of the land below still is a good guess, but not more than a step.</summary>
    private static float Ground(Worn worn, float x, float z)
    {
        var land = TerrainUtilities.GetTerrainHeight(new Vector3(x, worn.Height, z));
        return worn.Height + Mathf.Clamp(land - worn.Terrain, -Climbs, Climbs);
    }

    private static Transform Nearest(Vector3 place)
    {
        Transform nearest = null;
        var least = SeesWithin;
        foreach (var player in PlayerLocation._players)
        {
            if (player == null || !player.IsActive || Vector3.Distance(player.transform.position, place) is var far && far >= least)
                continue;
            (nearest, least) = (player.transform, far);
        }

        return nearest;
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
        if (worn.Act is not (BearAct.Roars or BearAct.Swipes) || worn.Actor.IsDead() || time > 0.5f && up <= 0f)
        {
            // Growling and wincing go on for a while, but the moose need not do anything for it.
            if (time > ActLasts || worn.Actor.IsDead())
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
        var head = worn.Parts[worn.Motion.Head].position.y - actor.transform.position.y;
        var alive = head is > 0.1f and < 4f && Vector3.Distance(worn.Parts[worn.Motion.Hips].position, actor.transform.position) < 2.5f;
        return (alive && moose == 0 && worn.Hidden.Count > 0 && worn.Fur.enabled && worn.Fur.sharedMesh != null && worn.Hides != null && worn.Hides._min == BearRules.HidesLeast,
            FormattableString.Invariant($"bear on {worn.Hidden.Count} hidden parts, {moose} of the moose seen, {worn.Look.Name} of {worn.Fur.sharedMaterial?.shader.name}, head {head:0.00} m high, {worn.Posture}, {worn.Motion.Speed:0.0} m/s, {worn.Motion.Doing}, box {size.x:0.0} {size.y:0.0} {size.z:0.0}, seen now {worn.Fur.isVisible}, hides {worn.Hides?._min} to {worn.Hides?._max}"));
    }
}
