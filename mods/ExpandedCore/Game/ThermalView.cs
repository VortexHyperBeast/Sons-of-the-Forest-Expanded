using Sons.Ai.Vail;
using Sons.Multiplayer;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ExpandedCore;

/// <summary>
/// Paints who is warm. The game's renderer draws the bodies a second time with one plain see-through color ("paint"). That color is clear for everything
/// and only gets a value for those marked here, so nothing cold shows up and nothing shines through walls. Meanwhile the bodies are on a layer that the game
/// hardly uses: their own is shared with most of the world, and all of that would be drawn a second time.
/// If the game has no fitting shader, the bodies glow by their own material instead ("glow").
/// </summary>
internal sealed class ThermalView
{
    private const string PlainShader = "HDRP/Unlit";
    private const string PlainPass = "ForwardOnly";
    private const string SeeThrough = "_SURFACE_TYPE_TRANSPARENT";
    private const string CutOut = "_ALPHATEST_ON";
    private const string Fog = "_ENABLE_FOG_ON_TRANSPARENT";
    private const int OwnLayer = 31; // "noCollide": one object in the whole game, layer 0 has 94000 (counted in its files).
    private const float PassEvery = 0.25f;
    private const float LookAgainAfter = 5f; // Clothes, armour and new bodies.
    private const float MarkAgainAfter = 1f; // The game writes its own values over ours, for blood for example.
    private const int PerFrame = 2;

    /// <summary>Paint covers what is below it as much as its alpha says: One, OneMinusSrcAlpha.</summary>
    private static readonly (string Name, float Value)[] Covers =
    {
        ("_BlendMode", 0f), ("_SrcBlend", 1f), ("_DstBlend", 10f), ("_AlphaSrcBlend", 1f), ("_AlphaDstBlend", 10f), ("_EnableFogOnTransparent", 0f),
    };

    private static readonly int Paint = Shader.PropertyToID("_UnlitColor");
    private static readonly int Glow = Shader.PropertyToID("_EmissiveColor");
    private static readonly int GlowExposure = Shader.PropertyToID("_EmissiveExposureWeight");

    private enum Surface { Solid, Hair, Clear }

    private sealed class Body
    {
        public Transform Root;
        public VailActor Actor;
        public Warmth Kind;
        public readonly List<(Renderer Renderer, int Layer)> Parts = new();
        public float LookedAt = float.MinValue;
        public float MarkedAt = float.MinValue;
        public float DiedAt = -1f;
        public float Heat;
        public Vector3 Place;
        public bool Seen;
    }

    private readonly Dictionary<IntPtr, Body> _bodies = new();
    private readonly Queue<Body> _todo = new();
    private readonly List<IntPtr> _gone = new();
    private readonly Dictionary<IntPtr, Surface> _kinds = new(); // Of each material.
    private GameObject _object;
    private DrawRenderersCustomPass _pass;
    private Material _material;
    private MaterialPropertyBlock _block;
    private string _source = "not made";
    private bool _glow;
    private bool _on;
    private int _layers;
    private float _nextPass;
    private Grade _grade;
    private bool _ownLayer;
    private bool _failedNoted;

    public bool Clean => !_on && _bodies.Count == 0 && !(_object != null && _object.activeInHierarchy);

    public int Count(Warmth kind) => _bodies.Values.Count(b => b.Kind == kind && b.Heat > 0f && b.Parts.Count > 0);

    public string Describe() => $"heat by {(_glow ? "glow" : "paint")}, {_source}, {_bodies.Count} warm ones, {_bodies.Values.Sum(b => b.Parts.Count)} parts, drawn now {_object != null && _object.activeInHierarchy}, layers {string.Join(" ", Enumerable.Range(0, 32).Where(l => (_layers & 1 << l) != 0).Select(l => $"{l} {LayerMask.LayerToName(l)}"))}";

    public void Make()
    {
        _block = new MaterialPropertyBlock();
        _material = FindMaterial();
        _glow = _material == null;
        CoreLog.Info($"goggles: heat by {(_glow ? "glow" : "paint")}, {_source}");
        if (_material == null)
            return;
        _material.hideFlags = HideFlags.HideAndDontSave;
        _material.SetColor(Paint, Color.clear);
        if (_material.HasProperty(Glow))
            _material.SetColor(Glow, Color.black);
        if (_material.HasProperty("_UnlitColorMap"))
            _material.SetTexture("_UnlitColorMap", null);
        // The first one found was one that adds its light instead of covering, and that fades in fog (test-run420). A warm body shows through fog.
        _material.DisableKeyword(Fog);
        _material.DisableKeyword("_EMISSIVE_COLOR_MAP"); // The game ships no version with it and without fog.
        foreach (var (name, value) in Covers)
        {
            if (_material.HasProperty(name))
                _material.SetFloat(name, value);
        }

        _object = new GameObject("Expanded goggles heat");
        _object.SetActive(false);
        _object.transform.SetParent(LocalPlayer.MainCamTr, false);
        var volume = _object.AddComponent<CustomPassVolume>();
        volume.isGlobal = true;
        // Before the game scales the picture up and smooths it: later the depth would no longer fit.
        volume.injectionPoint = CustomPassInjectionPoint.BeforePostProcess;
        volume.targetCamera = LocalPlayer.MainCam;
        _pass = new DrawRenderersCustomPass
        {
            m_Name = "Expanded heat",
            enabled = true,
            targetColorBuffer = CustomPass.TargetBuffer.Camera,
            targetDepthBuffer = CustomPass.TargetBuffer.Camera,
            clearFlags = ClearFlag.None,
            renderQueueType = CustomPass.RenderQueueType.All,
            layerMask = 0,
            overrideMode = DrawRenderersCustomPass.OverrideMaterialMode.Material,
            overrideMaterial = _material,
            overrideMaterialPassName = PlainPass,
            overrideDepthState = true,
            depthCompareFunction = CompareFunction.LessEqual,
            depthWrite = false,
        };
        volume.customPasses.Add(_pass);
        Warm();
    }

    /// <summary>Goes through everything once while the world loads: compiling it at the first look cost two frames of over 3 ms (measured).</summary>
    private void Warm()
    {
        CheckLayer();
        Collect();
        var made = new GameObject("Expanded goggles warm up");
        made.AddComponent<SkinnedMeshRenderer>();
        var body = new Body { Root = made.transform, Actor = _bodies.Values.Select(b => b.Actor).FirstOrDefault(a => a != null) };
        // Twice: the second time it knows the parts already.
        for (var i = 0; i < 2; i++)
        {
            body.LookedAt = float.MinValue;
            Look(body, 0f, GoggleRules.UsualHeat);
        }

        AnyInView();
        Unmark(body);
        UnityEngine.Object.Destroy(made);
        _bodies.Clear();
        _todo.Clear();
        _kinds.Clear();
        _layers = 0;
        _pass.layerMask = 0;
    }

    /// <summary>
    /// The game only ships the versions of a shader that it uses itself. A see-through material it already has works for sure, one made here may not.
    /// </summary>
    private Material FindMaterial()
    {
        var shader = Shader.Find(PlainShader);
        if (shader == null)
        {
            _source = $"the game has no {PlainShader}";
            return null;
        }

        foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
        {
            if (material == null || material.shader == null || material.shader.Pointer != shader.Pointer || !material.IsKeywordEnabled(SeeThrough) || material.IsKeywordEnabled(CutOut) || material.FindPass(PlainPass) < 0)
                continue;
            _source = $"like the game's {material.name}";
            return new Material(material);
        }

        var made = new Material(shader);
        HDMaterial.SetSurfaceType(made, true);
        HDMaterial.ValidateMaterial(made);
        if (made.FindPass(PlainPass) < 0)
        {
            UnityEngine.Object.Destroy(made);
            _source = $"{PlainShader} has no {PlainPass}";
            return null;
        }

        _source = "a new material, the game had none to copy";
        return made;
    }

    public void Destroy()
    {
        Show(false);
        if (_object != null)
            UnityEngine.Object.Destroy(_object);
        if (_material != null)
            UnityEngine.Object.Destroy(_material);
        (_object, _material, _pass, _block) = (null, null, null, null);
        _layers = 0;
        _failedNoted = false;
        _source = "not made";
    }

    public void Show(bool on)
    {
        if (_on == on)
            return;
        _on = on;
        _nextPass = 0f;
        if (_object != null)
            _object.SetActive(false); // Update switches it on when somebody warm is in view.
        if (on)
            return;
        foreach (var body in _bodies.Values)
            Unmark(body);
        _bodies.Clear();
        _todo.Clear();
        _kinds.Clear();
        _layers = 0;
    }

    /// <summary>A few bodies per frame, everybody about four times a second.</summary>
    public void Update(float now, int percent, Grade grade)
    {
        if (grade != _grade)
        {
            _grade = grade;
            foreach (var body in _bodies.Values)
                body.MarkedAt = float.MinValue;
        }

        ShowPass();
        if (_todo.Count == 0)
        {
            if (now < _nextPass)
                return;
            _nextPass = now + PassEvery;
            CheckLayer();
            Collect();
            return;
        }

        for (var i = 0; i < PerFrame && _todo.Count > 0; i++)
            Look(_todo.Dequeue(), now, percent);
    }

    /// <summary>Nobody may vanish: only while the camera draws this layer, and as far as we look. Else everybody goes back to his own.</summary>
    private void CheckLayer()
    {
        var camera = LocalPlayer.MainCam;
        var ends = camera.layerCullDistances[OwnLayer];
        var fits = !_glow && (camera.cullingMask & 1 << OwnLayer) != 0 && (ends <= 0f || ends >= GoggleRules.Range);
        if (fits == _ownLayer)
            return;
        foreach (var body in _bodies.Values)
            Unmark(body);
        _bodies.Clear();
        _layers = 0;
        _ownLayer = fits;
    }

    /// <summary>With nobody warm in view the second drawing is left out.</summary>
    private void ShowPass()
    {
        if (_object == null)
            return;
        var show = !_glow && AnyInView();
        if (_object.activeSelf != show)
            _object.SetActive(show);
    }

    private bool AnyInView()
    {
        if (_bodies.Count == 0)
            return false;
        var eye = LocalPlayer.MainCamTr;
        var (from, way) = (eye.position, eye.forward);
        foreach (var body in _bodies.Values)
        {
            var to = body.Place - from;
            if (body.Heat > 0f && GoggleRules.MayBeInView(Vector3.Dot(way, to), to.magnitude))
                return true;
        }

        return false;
    }

    private void Collect()
    {
        var me = LocalPlayer.Transform.position;
        foreach (var body in _bodies.Values)
            body.Seen = false;
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor != null && Vector3.Distance(actor.transform.position, me) < GoggleRules.Range)
                Add(actor.Pointer, actor.transform, actor);
        }

        foreach (var entity in MultiplayerUtilities._playerEntities)
        {
            if (entity != null && entity.gameObject != LocalPlayer.GameObject && !entity.isOwner && Vector3.Distance(entity.transform.position, me) < GoggleRules.Range)
                Add(entity.Pointer, entity.transform, null);
        }

        _gone.Clear();
        foreach (var (id, body) in _bodies)
        {
            if (body.Seen)
                _todo.Enqueue(body);
            else
                _gone.Add(id);
        }

        foreach (var id in _gone)
        {
            Unmark(_bodies[id]);
            _bodies.Remove(id);
        }
    }

    private void Add(IntPtr id, Transform root, VailActor actor)
    {
        // The game uses a body again for somebody else.
        var kind = actor == null ? Warmth.Friend : KindOf(actor);
        if (!_bodies.TryGetValue(id, out var body))
            _bodies[id] = body = new Body { Root = root, Actor = actor };
        else if (body.Kind != kind)
            body.MarkedAt = float.MinValue;
        body.Kind = kind;
        body.Place = root.position;
        body.Seen = true;
    }

    private static Warmth KindOf(VailActor actor) => actor.TypeId switch
    {
        VailActorTypeId.Robby or VailActorTypeId.Virginia => Warmth.Friend,
        _ when Cloth.Wears(actor) => Warmth.Friend,
        _ => actor.ClassId is VailActorClassId.Cannibal or VailActorClassId.Creepy ? Warmth.Enemy : Warmth.Animal,
    };

    private void Look(Body body, float now, int percent)
    {
        if (body.Root == null)
            return;
        if (now >= body.LookedAt + LookAgainAfter)
        {
            body.LookedAt = now;
            FindParts(body);
        }

        var dead = body.Actor != null && body.Actor.IsDead();
        body.DiedAt = !dead ? -1f : body.DiedAt < 0f ? now : body.DiedAt;
        var heat = GoggleRules.Heat(body.Kind, Vector3.Distance(body.Root.position, LocalPlayer.Transform.position), dead ? now - body.DiedAt : -1f, percent);
        if (Math.Abs(heat - body.Heat) < 0.04f && now < body.MarkedAt + MarkAgainAfter)
            return;
        body.Heat = heat;
        body.MarkedAt = now;
        var (red, green, blue) = GoggleRules.Color(body.Kind, _grade);
        foreach (var (part, _) in body.Parts)
        {
            if (part == null)
                continue;
            part.GetPropertyBlock(_block);
            if (_glow)
            {
                _block.SetVector(Glow, new Vector4(red * heat, green * heat, blue * heat, 1f));
                _block.SetFloat(GlowExposure, 0f);
            }
            else
            {
                // As a vector: SetColor would take it for the color of a screen and darken it.
                _block.SetVector(Paint, new Vector4(red, green, blue, heat));
            }

            part.SetPropertyBlock(_block);
        }
    }

    /// <summary>Only skin and clothes, which move with the body. What somebody carries is cold.</summary>
    private void FindParts(Body body)
    {
        var known = body.Parts.ToDictionary(p => p.Renderer.Pointer, p => p.Layer);
        body.Parts.Clear();
        foreach (var part in body.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (part == null)
                continue;
            var place = part.gameObject;
            var layer = place.layer;
            if (layer == OwnLayer && known.TryGetValue(part.Pointer, out var before))
                layer = before;
            if (IsLeftOut(part, body.Kind))
            {
                if (place.layer != layer)
                    place.layer = layer;
                continue;
            }

            // What can be touched keeps its layer.
            var moves = _ownLayer && part.GetComponent<Collider>() == null;
            if (moves && place.layer != OwnLayer)
                place.layer = OwnLayer;
            body.Parts.Add((part, layer));
            _layers |= 1 << (moves ? OwnLayer : layer);
        }

        body.MarkedAt = float.MinValue;
        if (body.Parts.Count == 0 && !_failedNoted)
        {
            _failedNoted = true;
            CoreLog.Info($"goggles: {body.Root.name} has no skin to paint");
        }

        if (_pass != null && _pass.layerMask.value != _layers)
            _pass.layerMask = _layers;
    }

    /// <summary>
    /// The paint does not know the holes in a surface: hair would become solid sheets, and the clear lens before an eye would be painted twice.
    /// Animals keep their fur, it covers them.
    /// </summary>
    private bool IsLeftOut(Renderer part, Warmth kind)
    {
        var material = part.sharedMaterial;
        if (material == null)
            return false;
        if (!_kinds.TryGetValue(material.Pointer, out var made))
        {
            var shader = material.shader;
            _kinds[material.Pointer] = made = material.IsKeywordEnabled(SeeThrough) ? Surface.Clear : shader != null && shader.name.Contains("Hair") ? Surface.Hair : Surface.Solid;
        }

        return made == Surface.Clear || made == Surface.Hair && kind != Warmth.Animal;
    }

    private void Unmark(Body body)
    {
        foreach (var (part, layer) in body.Parts)
        {
            if (part == null)
                continue;
            var place = part.gameObject;
            if (place.layer == OwnLayer)
                place.layer = layer;
            // Only our own value: the game may have written others meanwhile, blood for example.
            part.GetPropertyBlock(_block);
            if (_glow)
            {
                var own = part.sharedMaterial;
                _block.SetColor(Glow, own != null && own.HasProperty(Glow) ? own.GetColor(Glow) : Color.black);
                _block.SetFloat(GlowExposure, own != null && own.HasProperty(GlowExposure) ? own.GetFloat(GlowExposure) : 1f);
            }
            else
            {
                _block.SetColor(Paint, Color.clear);
            }

            part.SetPropertyBlock(_block);
        }

        body.Parts.Clear();
    }

    /// <summary>For tests: compare both ways in the same scene.</summary>
    public string UseMethod(string method)
    {
        if (method is not ("paint" or "glow"))
            return "FAIL core goggles method paint or glow";
        if (method == "paint" && _material == null)
            return $"FAIL no paint: {_source}";
        var on = _on;
        Show(false);
        _glow = method == "glow";
        Show(on);
        return $"PASS {method}, {_source}";
    }
}
