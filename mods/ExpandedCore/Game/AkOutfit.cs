using Sons.Weapon;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Dresses the held copy of the game's rifle as an AK-74: the rifle goes on being held, aimed and swayed by the game, but it is not drawn, and
/// ours lies where it lies. Shots and reloading are our own animations on top. The same for the own hands and for other players.
/// </summary>
internal sealed class AkOutfit
{
    private const float HideEvery = 0.5f;
    private const float BlendIn = 0.12f, BlendOut = 0.18f, AimSpeed = 9f, HandSpeed = 8f;
    private const float MostCorrection = 20f; // Degrees: further away the game is not aiming yet.
    private const float NearestSight = 0.2f; // Of the camera, so that it does not look into the rear sight.

    /// <summary>Where ours lies in the game's rifle: the triggers are in the same place.</summary>
    private static Vector3 _seat = new(0f, -0.010f, -0.003f);
    private static Quaternion _seatTurn = Quaternion.identity;

    private static readonly Vector3 RearSight = new(0f, 0.1375f, 0.2459f), FrontSight = new(0f, 0.136f, 0.565f);
    private static readonly Quaternion SightsBack = Quaternion.Inverse(Quaternion.LookRotation(FrontSight - RearSight, Vector3.up));
    internal static readonly Vector3 Muzzle = new(0f, 0.103f, 0.665f);

    /// <summary>For tests: false leaves the hands as the game has them.</summary>
    internal static bool LeadsHands = true;

    private readonly RangedWeaponController _controller;
    private readonly RangedWeapon _weapon;
    private readonly GameObject _held;
    private readonly Animator _body;
    private readonly bool _own;
    private readonly Transform _rifle;
    private readonly GameObject _ak;
    private readonly Transform[] _parts;
    private readonly MeshRenderer _look;
    private readonly List<Renderer> _hidden = new();
    private readonly AkHand[] _hands = new AkHand[2];
    private readonly AkPose _pose = new(), _now = new(), _shotPose = new();
    private readonly AkClip _hold, _shot;
    private AkClip _clip;
    private float _clipAt, _shotAt = 100f, _aim, _nextHide, _leftHand = 1f;
    private bool _outDone, _inDone, _boltDone;
    private string _noHands = "";

    public AkOutfit(RangedWeaponController controller, RangedWeapon weapon, Animator body, bool own)
    {
        (_controller, _weapon, _held, _body, _own) = (controller, weapon, weapon.gameObject, body, own);
        _rifle = controller.transform.Find("Rifle") ?? controller.transform;
        var layer = weapon.gameObject.layer;
        foreach (var renderer in _held.GetComponentsInChildren<Renderer>(true))
        {
            layer = renderer.gameObject.layer;
            break;
        }

        _ak = AkModel.Whole(layer, true);
        _ak.transform.SetParent(_rifle, false);
        _parts = Enumerable.Range(0, _ak.transform.childCount).Select(i => _ak.transform.GetChild(i)).ToArray();
        _look = _parts[0].GetComponent<MeshRenderer>();
        (_hold, _shot) = (AkModel.Shape.Clips[AkRules.Hold], AkModel.Shape.Clips[AkRules.Shot]);
        for (var i = 0; i < 2 && body != null; i++)
        {
            _hands[i] = AkHand.Find(body, i, out var missing);
            if (_hands[i] == null)
                _noHands += $"{(i == 0 ? "left" : "right")} hand without {missing} ";
        }

        if (_noHands != "")
            CoreLog.Info($"ak: hands stay as in the game: {_noHands}");
        Hide();
    }

    public bool Alive => _controller != null && _weapon != null && _ak != null;
    public RangedWeaponController Controller => _controller;
    public RangedWeapon Weapon => _weapon;
    public bool Reloads => _clip != null;
    public string Clip => _clip?.Name ?? AkRules.Hold;

    /// <summary>The magazine sits: the rounds may be counted now. Only once per reload.</summary>
    public Action MagazineIn;

    public bool Fits(RangedWeapon weapon) => Alive && weapon != null && weapon.Pointer == _weapon.Pointer;

    public void Reload(string clip)
    {
        if (!AkModel.Shape.Clips.TryGetValue(clip, out _clip))
            return;
        _clipAt = 0f;
        _outDone = _inDone = _boltDone = false;
    }

    public void StopReload() => _clip = null;

    public void Shoot() => _shotAt = 0f;

    public void LateUpdate(float now, float seconds, bool leftHandFree)
    {
        if (!Alive || !_held.activeInHierarchy)
            return;
        if (now >= _nextHide)
        {
            _nextHide = now + HideEvery;
            Hide();
        }

        Advance(seconds);
        if (!_own && !_look.isVisible)
            return; // The game does not move the arms of somebody out of sight either.
        MakePose();
        PlaceRifle(seconds);
        _leftHand = Mathf.MoveTowards(_leftHand, leftHandFree ? 1f : 0f, seconds * HandSpeed);
        if (!LeadsHands)
            return;
        var ak = _ak.transform;
        var (place, turn) = (ak.position, ak.rotation);
        for (var i = 0; i < 2; i++)
        {
            if (_hands[i] is { Alive: true } hand)
                hand.Hold(_now, place, turn, i == 0 ? _leftHand : 1f);
        }

        // The rifle hangs on the right hand, which has just been moved.
        ak.SetPositionAndRotation(place, turn);
        MoveMuzzle();
    }

    private void Advance(float seconds)
    {
        _shotAt += seconds;
        if (_clip == null)
            return;
        _clipAt += seconds;
        var (magazineOut, magazineIn, bolt) = AkRules.Times(_clip.Name);
        Due(magazineOut, AkModel.Out, ref _outDone);
        if (!_inDone && _clipAt >= magazineIn)
        {
            Due(magazineIn, AkModel.In, ref _inDone);
            MagazineIn?.Invoke();
        }

        if (bolt > 0f)
            Due(bolt, AkModel.Bolt, ref _boltDone);
        if (_clipAt >= _clip.Length)
            _clip = null;
    }

    private void Due(float at, string sound, ref bool done)
    {
        if (done || _clipAt < at)
            return;
        done = true;
        AkModel.Play(sound, _ak.transform.position);
    }

    private void MakePose()
    {
        _hold.Sample(0f, _now);
        if (_clip != null)
        {
            _clip.Sample(_clipAt, _pose);
            _now.Mix(_pose, Mathf.Clamp01(Mathf.Min(_clipAt / BlendIn, (_clip.Length - _clipAt) / BlendOut)));
        }
        else if (_shotAt < _shot.Length)
        {
            _shot.Sample(_shotAt, _shotPose);
            _now.Mix(_shotPose, Mathf.Clamp01((_shot.Length - _shotAt) / 0.08f));
        }

        for (var i = 1; i < _parts.Length; i++)
        {
            _parts[i].localPosition = AkHand.Of(_now.Place(i));
            _parts[i].localRotation = AkHand.Of(_now.Turn(i));
        }

        Show(_parts[AkPose.Magazine], _clip == null || _pose.Shows(AkPose.Magazine));
        Show(_parts[AkPose.Spare], _clip != null && _pose.Shows(AkPose.Spare));
    }

    private static void Show(Transform part, bool on)
    {
        if (part.gameObject.activeSelf != on)
            part.gameObject.SetActive(on);
    }

    private void PlaceRifle(float seconds)
    {
        var turn = _rifle.rotation * _seatTurn;
        var place = _rifle.position + _rifle.rotation * _seat;
        if (_own)
        {
            var eyes = Camera.main;
            _aim = Mathf.MoveTowards(_aim, _controller.IsAiming && _clip == null ? 1f : 0f, seconds * AimSpeed);
            if (_aim > 0f && eyes != null)
            {
                // The game aims through its scope. Here both sights come onto the line the player looks along.
                var view = eyes.transform;
                var straight = Quaternion.LookRotation(view.forward, view.up) * SightsBack;
                var share = _aim * Mathf.Clamp01((MostCorrection - Quaternion.Angle(turn, straight)) / 5f);
                share = share * share * (3f - 2f * share);
                var away = Mathf.Max(NearestSight, Vector3.Dot(place + turn * RearSight - view.position, view.forward));
                var there = view.position + view.forward * away - straight * RearSight;
                turn = Quaternion.Slerp(turn, straight, share);
                place = Vector3.Lerp(place, there, share);
            }
        }

        place += turn * AkHand.Of(_now.Place(0));
        turn *= AkHand.Of(_now.Turn(0));
        _ak.transform.SetPositionAndRotation(place, turn);
        MoveMuzzle();
    }

    /// <summary>The game lets fire and smoke come out here.</summary>
    private void MoveMuzzle()
    {
        var muzzle = _weapon._projectileVisualTransform;
        if (muzzle != null)
            muzzle.SetPositionAndRotation(_ak.transform.TransformPoint(Muzzle), _ak.transform.rotation);
    }

    public Vector3 MuzzleAt => _ak.transform.TransformPoint(Muzzle);

    private void Hide()
    {
        foreach (var renderer in _held.GetComponentsInChildren<Renderer>(true))
        {
            // Smoke and fire of the game stay.
            if (renderer.forceRenderingOff || renderer.TryCast<MeshRenderer>() == null && renderer.TryCast<SkinnedMeshRenderer>() == null || renderer.transform.IsChildOf(_ak.transform) || IsFlash(renderer))
                continue;
            renderer.forceRenderingOff = true;
            _hidden.Add(renderer);
            if (_ak.layer != renderer.gameObject.layer)
            {
                _ak.layer = renderer.gameObject.layer;
                foreach (var part in _parts)
                    part.gameObject.layer = _ak.layer;
            }
        }
    }

    private static bool IsFlash(Renderer renderer) => renderer.GetComponentInParent<Sons.Gameplay.MuzzleFlash>() != null;

    public void Undress()
    {
        if (_ak != null)
            UnityEngine.Object.Destroy(_ak);
        foreach (var renderer in _hidden)
        {
            if (renderer != null)
                renderer.forceRenderingOff = false;
        }
    }

    // ---- tests ----

    public static void Seat(Vector3 move, Vector3 turn) => (_seat, _seatTurn) = (move, Quaternion.Euler(turn));

    /// <summary>Null when everything is as it should be.</summary>
    public string Wrong()
    {
        if (!Alive || !_look.enabled || !_look.gameObject.activeInHierarchy)
            return "the AK is not drawn";
        if (_hidden.Count == 0)
            return "the game's rifle is still drawn";
        if (_noHands != "")
            return _noHands;
        var (left, right) = Off();
        return left > 0.04f || right > 0.04f ? "a hand is not at the rifle" : null;
    }

    private (float Left, float Right) Off() => (_hands[0] == null || _leftHand < 1f ? 0f : _hands[0].Off(_now, _ak.transform.position, _ak.transform.rotation), _hands[1] == null ? 0f : _hands[1].Off(_now, _ak.transform.position, _ak.transform.rotation));

    /// <summary>How many degrees the sights are off the middle of the view, and how many cm.</summary>
    public (float Degrees, float Off) Sights()
    {
        var view = Camera.main.transform;
        var (rear, front) = (_ak.transform.TransformPoint(RearSight), _ak.transform.TransformPoint(FrontSight));
        return (Vector3.Angle(front - rear, view.forward), Vector3.Cross(rear - view.position, view.forward).magnitude * 100f);
    }

    public string Describe()
    {
        var (left, right) = Off();
        return FormattableString.Invariant($"{Clip}, drawn {_look.isVisible}, {_hidden.Count} parts of the rifle hidden, layer {LayerMask.LayerToName(_ak.layer)}, size {_ak.transform.lossyScale.x:0.00}, left palm {left * 100f:0.0} cm off, right {right * 100f:0.0} cm, {_weapon._ammo._currentCount} of {_weapon._ammo._maxCount} rounds");
    }
}
