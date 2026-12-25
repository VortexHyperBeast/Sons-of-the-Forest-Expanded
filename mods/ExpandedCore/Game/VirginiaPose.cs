using Sons.Ai.Vail;
using Sons.Weapon;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Guests see her standing while she is down when they came near after the fall: close to a player the game sends a pose only
/// at the moment it changes. The pose itself is known on the guest, so it is taken from there.
/// </summary>
internal sealed class VirginiaPose
{
    private const float LooksEvery = 0.5f;
    private const float FallTime = 2f;
    public const float LyingHead = 0.8f;
    private const int GentleTries = 3;
    private const int MostTries = 10;

    private VailActor _her;
    private Transform _head;
    private CoopMecanimReplicator _pose;
    private float _next;
    private float _dyingSince = -1f;
    private int _tries;

    public void Reset()
    {
        _her = null;
        _head = null;
        _pose = null;
        _dyingSince = -1f;
        _tries = 0;
    }

    /// <summary>Only on guests.</summary>
    public void Update(float now)
    {
        if (now < _next)
            return;
        _next = now + LooksEvery;
        var her = VailActorManager.FindActiveActor(VailActorTypeId.Virginia);
        if (her == null || !her.isActiveAndEnabled || !her.IsDying())
        {
            _dyingSince = -1f;
            _tries = 0;
            return;
        }

        if (_her == null || _her.Pointer != her.Pointer || _head == null)
        {
            _her = her;
            _head = HeadOf(her);
            _pose = her.GetComponentInChildren<CoopMecanimReplicator>(true) ?? her.GetComponentInParent<CoopMecanimReplicator>();
            _tries = 0;
        }

        if (_dyingSince < 0f)
            _dyingSince = now;
        if (_head == null || _pose == null || now - _dyingSince < FallTime || _tries >= MostTries)
            return;
        var height = Height(her, _head);
        if (height < LyingHead)
        {
            if (_tries > 0)
                CoreLog.Info(FormattableString.Invariant($"virginia: lies on the ground here now, her head is {height:0.00} m up, after {_tries} tries"));
            _tries = 0;
            return;
        }

        _tries++;
        _pose.UpdateMecanimPropertiesFromState();
        if (_tries == 1 || _tries == MostTries)
            CoreLog.Info(FormattableString.Invariant($"virginia: is down but stands here, her head is {height:0.00} m up, try {_tries}, {Describe()}"));
        if (_tries <= GentleTries)
        {
            _pose.UpdateRemote(true);
            return;
        }

        // Not gently, but at once.
        var layers = _pose._layersToSync;
        for (var i = 0; i < layers.Length; i++)
        {
            var pose = layers[i] == null ? 0 : layers[i].Hash_Recv != 0 ? layers[i].Hash_Recv : layers[i].Hash;
            if (pose != 0)
                _pose.ApplyHashToRemote(i, pose, true, layers[i].NormalizedTime, true);
        }
    }

    /// <summary>The first look at somebody's pose is slow. Changes nothing.</summary>
    public void Warm()
    {
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null)
                continue;
            _pose = actor.GetComponentInChildren<CoopMecanimReplicator>(true) ?? actor.GetComponentInParent<CoopMecanimReplicator>();
            if (HeadOf(actor) is not { } head || _pose == null)
                continue;
            _ = (Height(actor, head), Describe());
            break;
        }

        Reset();
    }

    /// <summary>The pose on this PC and the one the host sent, for the log.</summary>
    private string Describe()
    {
        var animator = _pose._targetAnimator;
        var layers = _pose._layersToSync;
        if (animator == null || layers == null)
            return "no poses to compare";
        var parts = new List<string>();
        for (var i = 0; i < layers.Length; i++)
        {
            if (layers[i] != null)
                parts.Add($"{layers[i].Name}: here {animator.GetCurrentAnimatorStateInfo(layers[i].LayerIndex).fullPathHash}, sent {layers[i].Hash_Recv}/{layers[i].Hash}");
        }

        return string.Join("; ", parts);
    }

    public static Transform HeadOf(VailActor actor)
    {
        foreach (var node in actor.GetComponentsInChildren<DamageNode>())
        {
            if (GunRules.ZoneOf(node.GetName(), node.gameObject.name) == Zone.Head)
                return node.transform;
        }

        return null;
    }

    public static float Height(VailActor actor, Transform head) => head.position.y - actor.transform.position.y;
}
