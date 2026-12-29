using Sons.Item;
using Sons.Items.Core;
using Sons.Weapon;
using TheForest.Items.Inventory;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ExpandedCore;

/// <summary>
/// Dresses a lighter that somebody holds as a torch: the lighter goes on being held, so that hand, arm and everything the game does with it
/// stay right, but it is not drawn and a copy of the game's own torch sits in the fist instead.
/// </summary>
internal sealed class TorchOutfit
{
    private const float SeatAfter = 0.7f;
    private const float SeatAnyway = 2.5f;
    private const float OthersFade = 60f;
    private const float FireCheck = 0.5f;

    public static readonly Type[] GameTypes =
    {
        typeof(PlasmaLighterController), typeof(TorchWeaponController), typeof(EffectFadeController), typeof(HeldItemIdentifier), typeof(HDAdditionalLightData),
        typeof(Light), typeof(Animator), typeof(Renderer), typeof(Collider), typeof(ItemRenderable),
    };

    private readonly record struct Seat(Vector3 Place, Quaternion Turn);

    private static GameObject _shelf;
    private static GameObject _template;
    private static readonly Seat?[] Seats = new Seat?[2]; // Of others, own.
    private static Vector3 _moved;
    private static Quaternion _turned = Quaternion.identity;
    private static bool _toldBones;
    /// <summary>What the game's torch has directly below it before its model arrives.</summary>
    private static readonly HashSet<string> OwnParts = new();

    private readonly PlasmaLighterController _lighter;
    private readonly Animator _animator;
    private readonly bool _own;
    private readonly float _since;
    private readonly List<Renderer> _hidden = new();
    private readonly List<Behaviour> _lampsOff = new();
    private readonly GameObject _torch;
    private readonly EffectFadeController _fire;
    private readonly GameObject _fireLight;
    private readonly GameObject _fireSource;
    private readonly GameObject _fill;
    private bool _seated;
    private bool _layered;
    private float _litAt;

    public TorchOutfit(PlasmaLighterController lighter, Animator animator, bool own, float now)
    {
        _lighter = lighter;
        _animator = animator;
        _own = own;
        _since = now;
        _torch = UnityEngine.Object.Instantiate(_template, lighter.transform);
        _torch.name = "ExpandedTorch";
        _fire = _torch.GetComponent<EffectFadeController>();
        _fireLight = Child(_torch.transform, "FireLight")?.gameObject;
        _fireSource = Child(_torch.transform, "FireSource")?.gameObject;
        _fill = Child(_torch.transform, "FirstPersonFillLight")?.gameObject;
        if (_fill != null)
            _fill.SetActive(false);
        if (!own)
        {
            // Shadows of a moving light are dear, and nobody sees them from there.
            foreach (var data in _torch.GetComponentsInChildren<HDAdditionalLightData>(true))
            {
                data.EnableShadows(false);
                data.fadeDistance = OthersFade;
            }
        }

        if (Seats[own ? 1 : 0] is { } seat)
        {
            Place(seat);
            _seated = true;
        }
        else
        {
            FindSeat();
        }

        Hide();
    }

    public bool Lit { get; private set; }

    public bool Alive => _lighter != null && _torch != null;

    public bool Fits(PlasmaLighterController lighter) => Alive && lighter != null && lighter.Pointer == _lighter.Pointer;

    /// <summary>Copies the game's torch and takes out what makes it a weapon. Once per world, because it takes a moment.</summary>
    public static bool MakeTemplate(ItemData torch)
    {
        if (_template != null)
            return true;
        var held = torch.HeldPrefab;
        if (held == null)
            return false;
        // Nothing below something switched off wakes up.
        _shelf = new GameObject("ExpandedTorchShelf");
        _shelf.SetActive(false);
        var copy = UnityEngine.Object.Instantiate(held.gameObject, _shelf.transform);
        Remove(copy.GetComponent<TorchWeaponController>());
        Remove(copy.GetComponent<HeldItemIdentifier>());
        foreach (var name in new[] { "collide", "WetnessProxy" })
            Child(copy.transform, name)?.gameObject.SetActive(false);
        foreach (var collider in copy.GetComponentsInChildren<Collider>(true))
        {
            if (!collider.isTrigger || collider.name == "FireSource")
                collider.enabled = false;
        }

        OwnParts.Clear();
        for (var i = 0; i < copy.transform.childCount; i++)
            OwnParts.Add(copy.transform.GetChild(i).name);
        _template = copy;
        return true;
    }

    public static void Forget()
    {
        if (_shelf != null)
            UnityEngine.Object.Destroy(_shelf);
        _shelf = _template = null;
        Seats[0] = Seats[1] = null;
        _moved = Vector3.zero;
        _turned = Quaternion.identity;
        _toldBones = false;
    }

    private static void Remove(Component component)
    {
        if (component != null)
            UnityEngine.Object.DestroyImmediate(component);
    }

    private static Transform Child(Transform root, string name)
    {
        foreach (var child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == name)
                return child;
        }

        return null;
    }

    public void Burn(bool on, float now)
    {
        if (on == Lit || !Alive)
            return;
        Lit = on;
        _litAt = now;
        if (on)
            _fire.FadeIn();
        else
            _fire.FadeOut();
        if (_fill != null && _own)
            _fill.SetActive(on);
    }

    /// <summary>The game switches the lighter's own light on again whenever it feels like it.</summary>
    public void Dim()
    {
        Off(_lighter._localPlayerLight);
        Off(_lighter._remotePlayerLight);
    }

    /// <summary>A few times a second.</summary>
    public void Keep(float now)
    {
        Dim();
        Hide();
        if (!_seated && now > _since + SeatAfter && (now > _since + SeatAnyway || !_own || _lighter.IsItemIdle()))
        {
            if (FindSeat() is { } seat)
                Seats[_own ? 1 : 0] = seat;
            _seated = true;
        }

        if (!_layered)
            Layer();
        if (!Lit || now < _litAt + FireCheck)
            return;
        Need(_fireLight);
        Need(_fireSource);
    }

    /// <summary>Back to the game's lighter.</summary>
    public void Undress()
    {
        if (_torch != null)
            UnityEngine.Object.Destroy(_torch);
        foreach (var renderer in _hidden)
        {
            if (renderer != null)
                renderer.forceRenderingOff = false;
        }

        foreach (var lamp in _lampsOff)
        {
            if (lamp != null)
                lamp.enabled = true;
        }
    }

    private static void Need(GameObject part)
    {
        if (part == null || part.activeSelf)
            return;
        part.SetActive(true);
        CoreLog.Info($"torch: {part.name} had to be switched on");
    }

    private void Off(Light lamp)
    {
        if (lamp == null || !lamp.enabled)
            return;
        lamp.enabled = false;
        if (_lampsOff.All(l => l.Pointer != lamp.Pointer))
            _lampsOff.Add(lamp);
    }

    private void Hide()
    {
        foreach (var renderer in _lighter.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.forceRenderingOff || renderer.transform.IsChildOf(_torch.transform))
                continue;
            renderer.forceRenderingOff = true;
            _hidden.Add(renderer);
        }
    }

    /// <summary>The torch's model arrives a moment later. It belongs to the same layer as the lighter, or the player's camera may not draw it.</summary>
    private void Layer()
    {
        var parts = Model();
        if (parts.Count == 0 || _hidden.Count == 0 || _hidden[0] == null)
            return;
        foreach (var part in parts)
            part.gameObject.layer = _hidden[0].gameObject.layer;
        // Colliders come with the model. Inside the player's own body they would only push at things.
        foreach (var collider in _torch.GetComponentsInChildren<Collider>(true))
        {
            if (collider.name != "FireSource")
                collider.enabled = false;
        }

        _layered = true;
    }

    /// <summary>The game puts a loaded model next to its "Renderable" and not below it.</summary>
    private List<Renderer> Model()
    {
        var found = new List<Renderer>();
        for (var i = 0; i < _torch.transform.childCount; i++)
        {
            var part = _torch.transform.GetChild(i);
            if (part.name == "Renderable" || !OwnParts.Contains(part.name))
                found.AddRange(part.GetComponentsInChildren<Renderer>(true));
        }

        return found;
    }

    // ---- the fist ----

    /// <summary>The handle goes through the middle of the fist, the flame comes out above the index finger.</summary>
    private Seat? FindSeat()
    {
        var lighter = _lighter.transform;
        if (!Fist(out var middle, out var up, out var forward))
        {
            Place(new Seat(Vector3.zero, Quaternion.Inverse(lighter.rotation) * Quaternion.LookRotation(-lighter.up, lighter.forward)));
            return null;
        }

        // In the game's model the flame is at the back end.
        var seat = new Seat(lighter.InverseTransformPoint(middle), Quaternion.Inverse(lighter.rotation) * Quaternion.LookRotation(-up, forward));
        Place(seat);
        return seat;
    }

    private void Place(Seat seat)
    {
        var torch = _torch.transform;
        torch.localPosition = seat.Place;
        torch.localRotation = seat.Turn * _turned;
        torch.localPosition += torch.localRotation * _moved;
        var scale = _lighter.transform.lossyScale;
        torch.localScale = new Vector3(Whole(scale.x), Whole(scale.y), Whole(scale.z));
    }

    private static float Whole(float scale) => Mathf.Abs(scale) < 0.001f ? 1f : 1f / scale;

    private bool Fist(out Vector3 middle, out Vector3 up, out Vector3 forward)
    {
        middle = up = forward = Vector3.zero;
        var hand = Bone(HumanBodyBones.LeftHand, "LeftHand");
        var index = Bone(HumanBodyBones.LeftIndexProximal, "LeftHandIndex1");
        var little = Bone(HumanBodyBones.LeftLittleProximal, "LeftHandPinky1");
        var knuckle = Bone(HumanBodyBones.LeftMiddleProximal, "LeftHandMiddle1");
        var joint = Bone(HumanBodyBones.LeftMiddleIntermediate, "LeftHandMiddle2");
        var tip = Bone(HumanBodyBones.LeftMiddleDistal, "LeftHandMiddle3");
        if (hand == null || index == null || little == null || knuckle == null || joint == null || tip == null)
        {
            if (!_toldBones && _animator != null)
            {
                _toldBones = true;
                var names = _animator.GetComponentsInChildren<Transform>(true).Select(t => t.name).Where(n => n.Contains("hand", StringComparison.OrdinalIgnoreCase)).Distinct().Take(60);
                CoreLog.Info($"torch: fingers not found, human skeleton {_animator.isHuman}, hands: {string.Join(", ", names)}");
            }

            return false;
        }

        middle = (knuckle.position + joint.position + tip.position) / 3f;
        up = (index.position - little.position).normalized;
        forward = (knuckle.position - hand.position).normalized;
        return up != Vector3.zero;
    }

    private Transform Bone(HumanBodyBones bone, string name)
    {
        if (_animator == null)
            return null;
        var found = _animator.isHuman ? _animator.GetBoneTransform(bone) : null;
        if (found != null)
            return found;
        foreach (var part in _animator.GetComponentsInChildren<Transform>(true))
        {
            if (part.name.EndsWith(name, StringComparison.OrdinalIgnoreCase))
                return part;
        }

        return null;
    }

    // ---- tests ----

    /// <summary>Moves (metres) and turns (degrees) the torch in the fist, to find a better place without a new build.</summary>
    public void Adjust(Vector3 move, Vector3 turn)
    {
        _moved = move;
        _turned = Quaternion.Euler(turn);
        if (Seats[_own ? 1 : 0] is { } seat)
            Place(seat);
        else
            FindSeat();
    }

    public void Reseat() => Seats[_own ? 1 : 0] = FindSeat();

    public string Describe()
    {
        var model = Model();
        var light = _fireLight == null ? null : _fireLight.GetComponent<Light>();
        var place = _torch.transform.localPosition;
        var turn = _torch.transform.localEulerAngles;
        var flame = Vector3.Angle(-_torch.transform.forward, Vector3.up);
        var lamps = new[] { _lighter._localPlayerLight, _lighter._remotePlayerLight }.Count(l => l != null && l.isActiveAndEnabled);
        return FormattableString.Invariant(
            $"{(Lit ? "burns" : "does not burn")}, model parts {model.Count} ({model.Count(m => m.enabled && m.gameObject.activeInHierarchy)} drawn), light {(light != null && light.isActiveAndEnabled ? "on" : "off")}, intensity {(light == null ? 0f : light.intensity):0.#}, shadows {(light == null ? "none" : light.shadows)}, {_hidden.Count} parts of the lighter hidden, {lamps} lights of the lighter on, fist {(Seats[_own ? 1 : 0] == null ? "NOT found" : "found")}, flame {flame:0} degrees from upright, in the lighter at {place.x:0.000} {place.y:0.000} {place.z:0.000} turned {turn.x:0} {turn.y:0} {turn.z:0}");
    }

    /// <summary>Null when everything is as it should be.</summary>
    public string Wrong()
    {
        if (!Model().Any(m => m.enabled && m.gameObject.activeInHierarchy))
            return "the torch has no model";
        var light = _fireLight == null ? null : _fireLight.GetComponent<Light>();
        if (Lit != (light != null && light.isActiveAndEnabled))
            return "its light is not as it should be";
        if (_hidden.Count == 0)
            return "the lighter is still drawn";
        return Seats[_own ? 1 : 0] == null ? "the fist was not found" : null;
    }
}
