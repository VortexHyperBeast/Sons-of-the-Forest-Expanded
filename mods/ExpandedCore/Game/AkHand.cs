using UnityEngine;
using Numerics = System.Numerics;

namespace ExpandedCore;

/// <summary>
/// One arm of a player, led to the rifle: the game's own arm, so skin, clothes and gloves stay. The palm goes to where the animation has it,
/// the elbow stays on the side where the game has it, and each finger bone is turned the way the animation points it.
/// </summary>
internal sealed class AkHand
{
    private static readonly string[] Fingers = { "Thumb", "Index", "Middle", "Ring", "Pinky" };

    private readonly Transform _upper, _lower, _hand;
    private readonly Transform[,] _bones = new Transform[5, 3];
    private readonly Transform[] _tips = new Transform[5];
    private readonly Quaternion _palm; // The palm as seen from the bone of the hand.
    private readonly float _length;
    private readonly int _side;

    private AkHand(int side, Transform upper, Transform lower, Transform hand, Transform[,] bones, Transform[] tips)
    {
        (_side, _upper, _lower, _hand, _bones, _tips) = (side, upper, lower, hand, bones, tips);
        var knuckle = bones[2, 0].position - hand.position;
        _length = knuckle.magnitude;
        _palm = Quaternion.Inverse(hand.rotation) * Quaternion.LookRotation(knuckle, bones[1, 0].position - bones[4, 0].position);
    }

    /// <param name="side">0 left, 1 right.</param>
    /// <returns>Null when a bone is missing; <paramref name="missing"/> says which.</returns>
    public static AkHand Find(Animator animator, int side, out string missing)
    {
        var name = side == 0 ? "Left" : "Right";
        var all = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in animator.GetComponentsInChildren<Transform>(true))
        {
            var at = part.name.IndexOf(name, StringComparison.OrdinalIgnoreCase);
            if (at >= 0)
                all.TryAdd(part.name[at..], part);
        }

        var human = animator.isHuman;
        var gone = new List<string>();

        Transform Bone(HumanBodyBones bone, string end, bool needed = true)
        {
            var found = human && bone != HumanBodyBones.LastBone ? animator.GetBoneTransform(bone) : null;
            if (found == null && !all.TryGetValue(name + end, out found) && needed)
                gone.Add(name + end);
            return found;
        }

        var first = side == 0 ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal;
        var hand = Bone(side == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand, "Hand");
        // The arm is what the hand hangs on, whatever it is called: some skeletons have bones of twisting in between.
        var lower = Bone(side == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, "ForeArm");
        var upper = Bone(side == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm, "Arm");
        var bones = new Transform[5, 3];
        var tips = new Transform[5];
        for (var finger = 0; finger < 5; finger++)
        {
            for (var bone = 0; bone < 3; bone++)
                bones[finger, bone] = Bone(first + finger * 3 + bone, $"Hand{Fingers[finger]}{bone + 1}");
            tips[finger] = Bone(HumanBodyBones.LastBone, $"Hand{Fingers[finger]}4", false);
        }

        missing = string.Join(", ", gone);
        return gone.Count > 0 ? null : new AkHand(side, upper, lower, hand, bones, tips);
    }

    public bool Alive => _hand != null && _upper != null;

    /// <summary>After the game has moved the player in this frame.</summary>
    public void Hold(AkPose pose, Vector3 rifle, Quaternion turn, float share)
    {
        if (share <= 0.001f)
            return;
        var palm = turn * Of(pose.Palm(_side));
        var wrist = rifle + turn * Of(pose.Knuckle(_side)) - palm * Vector3.forward * _length;
        var hand = palm * Quaternion.Inverse(_palm);
        if (share < 1f)
        {
            wrist = Vector3.Lerp(_hand.position, wrist, share);
            hand = Quaternion.Slerp(_hand.rotation, hand, share);
        }

        Reach(wrist);
        _hand.rotation = hand;
        palm = hand * _palm;
        for (var finger = 0; finger < 5; finger++)
        {
            for (var i = 0; i < 3; i++)
            {
                var bone = _bones[finger, i];
                var next = i < 2 ? _bones[finger, i + 1] : _tips[finger];
                // Without a bone at the tip the last one points on from the one before.
                var points = next != null ? next.position - bone.position : bone.rotation * bone.localPosition;
                var wanted = palm * Of(pose.Finger(_side, finger, i));
                var change = Quaternion.FromToRotation(points, wanted);
                bone.rotation = (share < 1f ? Quaternion.Slerp(Quaternion.identity, change, share) : change) * bone.rotation;
            }
        }
    }

    /// <summary>How far the palm is from where it should be, for tests.</summary>
    public float Off(AkPose pose, Vector3 rifle, Quaternion turn) => Vector3.Distance(_bones[2, 0].position, rifle + turn * Of(pose.Knuckle(_side)));

    private void Reach(Vector3 wrist)
    {
        var (shoulder, elbow, end) = (_upper.position, _lower.position, _hand.position);
        var (upper, lower) = ((elbow - shoulder).magnitude, (end - elbow).magnitude);
        var way = wrist - shoulder;
        var far = Mathf.Clamp(way.magnitude, Mathf.Abs(upper - lower) + 0.005f, upper + lower - 0.002f);
        way = way.normalized;
        var aside = Vector3.ProjectOnPlane(elbow - shoulder, way);
        if (aside.sqrMagnitude < 0.000001f)
            aside = Vector3.ProjectOnPlane(Vector3.down, way);
        var along = (upper * upper + far * far - lower * lower) / (2f * far);
        var bent = shoulder + way * along + aside.normalized * Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
        _upper.rotation = Quaternion.FromToRotation(elbow - shoulder, bent - shoulder) * _upper.rotation;
        _lower.rotation = Quaternion.FromToRotation(_hand.position - _lower.position, shoulder + way * far - _lower.position) * _lower.rotation;
    }

    internal static Vector3 Of(Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    internal static Quaternion Of(Numerics.Quaternion q) => new(q.X, q.Y, q.Z, q.W);
}
