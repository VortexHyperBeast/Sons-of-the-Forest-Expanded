using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Endnight.Animation;

namespace ExpandedMenus;

/// <summary>
/// The picture of a character next to the list: the game's own head and jacket, alive in the cave of the title, in front of the arms.
/// The parts come without a body, only with the names of their bones and where each bone was when the part was made. The bones are
/// made here from that, all parts agree on them (checked by tools/faces-lookup.py). Nothing of the game is changed or kept.
/// </summary>
internal static class Face
{
    /// <summary>How far in front of the camera, in metres. The body is made smaller to fit, so that no rock stands in it.</summary>
    private const float Distance = 1.7f;

    /// <summary>The picture is this many metres of a body high, the head at this place in it (0 to 1, from the left and from below).</summary>
    private const float BodyHigh = 0.95f, HeadAcross = 0.66f, HeadUp = 0.6f;

    /// <summary>The light on the face in lux. The title scene is shown at exposure 10.5, its own lights give 2000 to 8000 lux.</summary>
    private const float Lux = 4500, LightAngle = 40;
    private const float FadeIn = 0.45f, FadeOut = 0.12f, Patience = 8, LateFor = 120, EyeSlack = 0.02f;
    private const string HeadBone = "Hips/Spine/Spine1/Spine2/Neck/Neck1/Head", LeftArm = "Hips/Spine/Spine1/Spine2/LeftShoulder/LeftArm", RightArm = "Hips/Spine/Spine1/Spine2/RightShoulder/RightArm";

    private static Vector3 _at;
    private static Quaternion _look;
    private static float _fov;
    private static bool _placed;

    private static GameObject _store, _body, _lamp;
    private static HDAdditionalLightData _light;
    private static Transform _coming, _jacket, _parts, _turn, _head;
    private static Quaternion _headBase;
    private static float _askedAt, _shine, _strength = 1, _eyesOff;
    private static int? _asked, _shown, _failed;
    private static readonly List<SkinnedMeshRenderer> Skins = new();
    private static readonly List<(Transform Place, float Since)> Late = new();
    private static long _cost;

    /// <summary>Who is to be seen, null for nobody.</summary>
    internal static int? Wanted { get; private set; }

    /// <summary>The camera of the title scene without its drift.</summary>
    internal static void Place(Vector3 at, Quaternion look, float fov)
    {
        (_at, _look, _fov) = (at, look, fov);
        _placed = true;
    }

    internal static void Want(int? number) => Wanted = number is { } n && Bodies.Head(n) != null ? n : null;

    /// <summary>Every frame of the title menu.</summary>
    internal static void Update(float now, float dt)
    {
        if (!_placed || (Wanted == null && _body == null && _coming == null))
            return;
        if (Wanted != null && Wanted != _shown && _coming == null && Wanted != _failed)
            Ask(Wanted.Value, now);
        if (_coming != null)
            Come(now);
        if (_body == null)
            return;

        // The old one goes into the dark before the new one steps out of it.
        var to = Wanted != null && Wanted == _shown ? 1f : 0f;
        _shine = Mathf.MoveTowards(_shine, to, dt / (to > 0 ? FadeIn : FadeOut));
        if (_shine <= 0 && Wanted != _shown && (Wanted == null || _failed == Wanted))
        {
            Drop();
            return;
        }

        _light.SetIntensity(Candela * _shine * _shine, LightUnit.Candela);
        _body.SetActive(_shine > 0);
        var yaw = 14 + Mathf.Sin(now * 0.45f) * 22;
        _turn.localRotation = Quaternion.Euler(0, yaw, 0);
        // The head turns less than the body: it goes on looking at the player.
        if (_head)
            _head.rotation = _turn.rotation * Quaternion.Euler(Mathf.Sin(now * 0.7f) * 1.5f, -yaw * 0.45f, Mathf.Sin(now * 0.31f) * 1.2f) * _headBase;
    }

    private static float Size => 2 * Distance * Mathf.Tan(_fov * 0.5f * Mathf.Deg2Rad) / BodyHigh;
    private static float LampAway => Distance * 0.55f;
    private static float Candela => Lux * _strength * LampAway * LampAway;

    // ---------------------------------------------------------------- loading

    private static void Ask(int number, float now)
    {
        if (_store == null)
        {
            // Switched off, so nothing in it is drawn and none of the game's scripts on it runs.
            _store = new GameObject("Expanded characters");
            _store.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(_store);
        }

        if (_jacket == null)
            _jacket = Load("Jacket", Bodies.Jacket);

        _failed = null;
        _asked = number;
        _askedAt = now;
        _coming = Load("Head", Bodies.Head(number));
    }

    private static Transform Load(string name, string key)
    {
        var place = new GameObject(name).transform;
        place.SetParent(_store.transform, false);
        // It is there as soon as the place has something in it.
        Addressables.InstantiateAsync((Il2CppSystem.String)key, place, false, true);
        return place;
    }

    private static void Come(float now)
    {
        var late = now - _askedAt > Patience;
        if (_coming.childCount == 0)
        {
            if (!late)
                return;
            Core.Log($"character picture: {Looks.Name(_asked!.Value)} did not load");
            _failed = _asked;
            _asked = null;
            Release(ref _coming);
            return;
        }

        // Somebody else was chosen meanwhile.
        if (_asked != Wanted)
        {
            _asked = null;
            Release(ref _coming);
            return;
        }

        if (_jacket.childCount == 0 && !late)
            return;
        // First the old one goes dark.
        if (_body != null && _shine > 0)
            return;
        var number = _asked!.Value;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var old = _parts;
        _parts = _coming;
        _coming = null;
        _asked = null;
        Unmake();
        Release(ref old);
        try
        {
            Make();
            _shown = number;
        }
        catch (Exception e)
        {
            Core.Err(e);
            _failed = number;
            Drop();
        }

        _cost = clock.ElapsedMilliseconds;
    }

    /// <summary>Every frame, also after the title menu is gone: what came too late goes again.</summary>
    internal static void Tidy()
    {
        for (var i = Late.Count - 1; i >= 0; i--)
        {
            var (place, since) = Late[i];
            if (place != null && place.childCount == 0 && Time.unscaledTime - since < LateFor)
                continue;
            Late.RemoveAt(i);
            if (place == null)
                continue;
            for (var n = place.childCount - 1; n >= 0; n--)
                Addressables.ReleaseInstance(place.GetChild(n).gameObject);
            UnityEngine.Object.Destroy(place.gameObject);
        }
    }

    private static void Release(ref Transform place)
    {
        if (place != null && place.childCount == 0)
        {
            // Still loading. Without its place the game would put it somewhere into the world.
            Late.Add((place, Time.unscaledTime));
        }
        else if (place != null)
        {
            for (var i = place.childCount - 1; i >= 0; i--)
                Addressables.ReleaseInstance(place.GetChild(i).gameObject);
            UnityEngine.Object.Destroy(place.gameObject);
        }

        place = null;
    }

    // ---------------------------------------------------------------- putting it together

    private sealed class Part
    {
        public SkinnedMeshRenderer Skin;
        public string[] Paths;
        public Matrix4x4[] Binds;
        public Matrix4x4 Node;
    }

    private static void Make()
    {
        var parts = new List<Part>();
        foreach (var place in new[] { _jacket, _parts })
        {
            if (place.childCount == 0)
                continue;
            var top = place.GetChild(0);
            foreach (var skin in top.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var names = skin.GetComponent<SkinnedMeshBoneRemapCache>()?.CachedBonePaths;
                var binds = skin.sharedMesh ? skin.sharedMesh.bindposes : null;
                if (names == null || binds == null || names.Count == 0 || names.Count != binds.Length)
                {
                    Core.Log($"character picture: {skin.name} left out, {names?.Count ?? 0} names for {binds?.Length ?? 0} bones");
                    continue;
                }

                var part = new Part { Skin = skin, Paths = new string[names.Count], Binds = new Matrix4x4[names.Count], Node = top.parent.worldToLocalMatrix * skin.transform.localToWorldMatrix };
                for (var i = 0; i < part.Paths.Length; i++)
                    (part.Paths[i], part.Binds[i]) = (names[i], binds[i]);
                parts.Add(part);
            }
        }

        if (!parts.Any(p => p.Skin.transform.IsChildOf(_parts)))
            throw new InvalidOperationException("the head has no part that can be shown");

        // The parts with the most bones first, the eyes know no other bones than their own.
        var bones = new Dictionary<string, Matrix4x4>();
        _eyesOff = 0;
        foreach (var part in parts.OrderByDescending(p => p.Paths.Length))
        {
            var to = Fit(part, bones);
            for (var i = 0; i < part.Paths.Length; i++)
                bones.TryAdd(part.Paths[i], to * part.Binds[i].inverse);
        }

        _body = new GameObject("Expanded character");
        _body.SetActive(false);
        _turn = new GameObject("Turn").transform;
        _turn.SetParent(_body.transform, false);
        var made = new Dictionary<string, Transform>();
        foreach (var (path, matrix) in bones.OrderBy(b => b.Key.Length))
        {
            var bone = new GameObject(Bodies.Name(path)).transform;
            bone.SetParent(Bodies.Above(path, made.Keys) is { } above ? made[above] : _turn, false);
            bone.position = matrix.GetColumn(3);
            bone.rotation = Quaternion.LookRotation(matrix.GetColumn(2), matrix.GetColumn(1));
            var size = ((Vector3)matrix.GetColumn(1)).magnitude / bone.parent.lossyScale.y;
            bone.localScale = Vector3.one * size;
            made[path] = bone;
        }

        // They stand there with their arms spread out.
        Lower(made, LeftArm, -1);
        Lower(made, RightArm, 1);
        _head = made.GetValueOrDefault(HeadBone);
        if (_head)
            _headBase = _head.rotation;

        foreach (var part in parts)
        {
            var one = new GameObject(part.Skin.name);
            one.transform.SetParent(_turn, false);
            var skin = one.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = part.Skin.sharedMesh;
            skin.sharedMaterials = part.Skin.sharedMaterials;
            var mine = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Transform>(part.Paths.Length);
            for (var i = 0; i < part.Paths.Length; i++)
                mine[i] = made[part.Paths[i]];
            skin.bones = mine;
            skin.rootBone = mine[0];
            for (var i = 0; i < skin.sharedMesh.blendShapeCount; i++)
                skin.SetBlendShapeWeight(i, part.Skin.GetBlendShapeWeight(i));
            skin.updateWhenOffscreen = true;
            skin.renderingLayerMask = part.Skin.renderingLayerMask;
            skin.shadowCastingMode = ShadowCastingMode.On;
            Skins.Add(skin);
        }

        Stand(made);
    }

    /// <summary>From the space of a part to the space of the body, where the feet are at zero and the face looks along z.</summary>
    private static Matrix4x4 Fit(Part part, Dictionary<string, Matrix4x4> bones)
    {
        for (var i = 0; i < part.Paths.Length; i++)
        {
            if (bones.TryGetValue(part.Paths[i], out var bone))
                return bone * part.Binds[i];
        }

        if (bones.Count == 0)
            return Matrix4x4.identity;
        // The eyes: some were made in the space of the body, some in one of their own. They belong behind their lids.
        var (best, off) = (part.Node, float.MaxValue);
        foreach (var to in new[] { Matrix4x4.identity, part.Node })
        {
            var far = 0f;
            for (var i = 0; i < part.Paths.Length; i++)
            {
                if (Bodies.Lid(part.Paths[i]) is { } lid && bones.Keys.FirstOrDefault(k => k.StartsWith(lid, StringComparison.Ordinal)) is { } found)
                    far = Mathf.Max(far, Vector3.Distance((to * part.Binds[i].inverse).GetColumn(3), bones[found].GetColumn(3)));
            }

            if (far < off)
                (best, off) = (to, far);
        }

        _eyesOff = Mathf.Max(_eyesOff, off);
        return best;
    }

    private static void Lower(Dictionary<string, Transform> made, string arm, float side)
    {
        if (!made.TryGetValue(arm, out var bone))
            return;
        // Somewhere further down the same arm.
        var next = made.Where(b => b.Key.StartsWith(arm + "/", StringComparison.Ordinal)).OrderByDescending(b => (b.Value.position - bone.position).sqrMagnitude).Select(b => b.Value).FirstOrDefault();
        if (next == null)
            return;
        var now = next.position - bone.position;
        if (now.sqrMagnitude > 0.0001f)
            bone.rotation = Quaternion.FromToRotation(now, new Vector3(side * 0.24f, -1, 0.08f)) * bone.rotation;
    }

    /// <summary>In front of the camera, turned to it, with a light of its own from the side: in the red light alone all look the same.</summary>
    private static void Stand(Dictionary<string, Transform> made)
    {
        var head = _head ? _head.position : new Vector3(0, 1.657f, 0);
        var size = Size;
        var high = size * BodyHigh;
        var (right, up, ahead) = (_look * Vector3.right, _look * Vector3.up, _look * Vector3.forward);
        var aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9;
        // The place of the head stays the same next to the list on a wide screen.
        var across = (HeadAcross - 0.5f) * Mathf.Min(aspect, 16f / 9);
        var face = _at + ahead * Distance + right * (across * high) + up * ((HeadUp - 0.5f) * high);
        var body = _body.transform;
        body.localScale = Vector3.one * size;
        body.rotation = Quaternion.LookRotation(_at - face, up);
        body.position = face - body.rotation * new Vector3(0, head.y * size, 0);

        if (_lamp == null)
        {
            _lamp = new GameObject("Expanded character light");
            _lamp.SetActive(false);
            _light = _lamp.AddHDLight(HDLightTypeAndShape.ConeSpot);
            _light.SetSpotAngle(LightAngle, 40);
            _light.EnableShadows(false);
            _light.affectsVolumetric = false;
        }

        _light.SetColor(new Color(1, 0.93f, 0.86f), -1);
        _light.SetRange(LampAway * 1.7f);
        _light.SetIntensity(0, LightUnit.Candela);
        _lamp.transform.position = face + (-ahead * 0.74f - right * 0.55f + up * 0.38f).normalized * LampAway;
        _lamp.transform.rotation = Quaternion.LookRotation(face - up * (0.08f * size) - _lamp.transform.position, up);
        _lamp.SetActive(true);
    }

    // ---------------------------------------------------------------- leaving

    private static void Unmake()
    {
        if (_body != null)
            UnityEngine.Object.Destroy(_body);
        if (_lamp != null)
            _lamp.SetActive(false);
        _body = null;
        _turn = _head = null;
        _shown = null;
        _shine = 0;
        Skins.Clear();
    }

    private static void Drop()
    {
        Unmake();
        Release(ref _parts);
    }

    /// <summary>The title menu goes: everything back to the game.</summary>
    internal static void Clear()
    {
        Want(null);
        Drop();
        Release(ref _coming);
        Release(ref _jacket);
        // What still loads keeps the store, it is used again the next time.
        if (_store != null && Late.Count == 0)
        {
            UnityEngine.Object.Destroy(_store);
            _store = null;
        }

        if (_lamp != null)
            UnityEngine.Object.Destroy(_lamp);
        _lamp = null;
        _light = null;
        _asked = _failed = null;
        _placed = false;
    }

    // ---------------------------------------------------------------- for the test console

    /// <summary>Brighter or darker than planned, to find the right number in the running game.</summary>
    internal static string Brightness(float times)
    {
        _strength = Mathf.Clamp(times, 0.05f, 20);
        return $"INFO light on the face {_strength:0.##} x {Lux:0} lux";
    }

    internal static string Check(string name)
    {
        if (string.Equals(name, Looks.Any, StringComparison.OrdinalIgnoreCase) || string.Equals(name, "nobody", StringComparison.OrdinalIgnoreCase))
            return _body == null ? "PASS nobody is shown" : $"FAIL {Told()}";
        if (_shown == null)
            return $"FAIL nobody is shown{(_placed ? "" : ", the title scene is not the one we know")}{(_asked is { } n ? $", {Looks.Name(n)} is loading" : "")}{(_failed is { } f ? $", {Looks.Name(f)} did not load" : "")}";
        var cam = Camera.main;
        var at = _head && cam ? cam.WorldToViewportPoint(_head.position) : Vector3.zero;
        var good = string.Equals(Looks.Name(_shown.Value), name, StringComparison.OrdinalIgnoreCase) && _shine >= 1 && Skins.Count >= 3 && Skins.All(s => s && s.isVisible) && _jacket.childCount > 0
            && _eyesOff < EyeSlack && at.z > 0 && at.x is > 0.5f and < 0.85f && at.y is > 0.4f and < 0.8f;
        return $"{(good ? "PASS" : "FAIL")} {Told()}, head at {at.x:0.00} {at.y:0.00}, {at.z:0.0} m away";
    }

    private static string Told() => $"{(_shown is { } n ? Looks.Name(n) : "somebody")} is shown, {Skins.Count} parts ({Skins.Count(s => s && s.isVisible)} seen), jacket {(_jacket != null && _jacket.childCount > 0 ? "on" : "missing")}, eyes {_eyesOff * 100:0.0} cm off, light {_shine:0.0}, put together in {_cost} ms";
}
