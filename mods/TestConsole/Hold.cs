using HarmonyLib;
using Sons.Ai.Vail;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>
/// A place that a character cannot walk out of. Only its own steps are taken away: it still plans its way, moves its legs and finds no
/// progress, like somebody who runs against a rock. Being put somewhere else (by the core or by the game itself) works as always.
/// Walls cannot do that: nothing solid stops Kelvin or Virginia, the game leads them only by its map of walkable ground.
/// </summary>
internal static class Hold
{
    /// <summary>More than anybody can walk in one frame.</summary>
    public const float Jump = 1.5f;
    private const float Slip = 0.05f;

    private static VailActor _actor;
    private static Vector3 _middle;
    private static Vector3 _at;
    private static float _radius;
    private static float _jump;
    private static float _wayAt;
    private static Func<bool> _byCore;

    public static bool Active { get; private set; }

    /// <summary>Steps that were taken away. 0 = the game moves the character in another way than expected.</summary>
    public static int Steps { get; private set; }

    /// <summary>How often it had moved in spite of that and was put back.</summary>
    public static int PutBack { get; private set; }

    /// <summary>How often the game began to look for a way.</summary>
    public static int Ways { get; private set; }

    /// <summary>How often the game itself got it out and it was put back.</summary>
    public static int Refused { get; private set; }

    /// <summary>Where it was put, for the log.</summary>
    public static string Jumps { get; private set; } = "";

    /// <param name="jump">From how far on being moved counts as being put somewhere.</param>
    /// <param name="byCore">Set: only the core may get it out, the game's own help is taken back.</param>
    public static void Start(VailActor actor, float radius, float jump = Jump, Func<bool> byCore = null)
    {
        _jump = jump;
        _byCore = byCore;
        _wayAt = actor._findPathStartTime;
        Ways = Refused = 0;
        _actor = actor;
        _middle = _at = actor.transform.position;
        _radius = radius;
        Steps = PutBack = 0;
        Jumps = "";
        Active = true;
    }

    public static void End()
    {
        Active = false;
        _actor = null;
    }

    /// <summary>Every frame.</summary>
    public static void Update()
    {
        if (!Active)
            return;
        if (_actor == null || !_actor.isActiveAndEnabled)
        {
            Jumps += " its body is gone;";
            End();
            return;
        }

        if (_actor._findPathStartTime != _wayAt)
        {
            _wayAt = _actor._findPathStartTime;
            Ways++;
        }

        var now = _actor.transform.position;
        var moved = Vector3.Distance(now, _at);
        if (moved >= _jump && _byCore != null && !_byCore())
        {
            if (++Refused <= 3)
                Jumps += FormattableString.Invariant($" the game {moved:0.0} m to {now.x:0.0} {now.y:0.0} {now.z:0.0}, put back;");
            _actor.SetPositionAndRotation(_at, _actor.transform.rotation, true);
        }
        else if (moved >= _jump)
        {
            Jumps += FormattableString.Invariant($" {moved:0.0} m to {now.x:0.0} {now.y:0.0} {now.z:0.0};");
            _at = now;
            if (Vector3.Distance(now, _middle) > _radius)
                End();
        }
        else if (moved > Slip)
        {
            PutBack++;
            _actor.SetPositionAndRotation(_at, _actor.transform.rotation, true);
        }
    }

    public static string Describe() => FormattableString.Invariant($"{Steps} steps taken away, put back {PutBack} times, taken back from the game {Refused} times, {Ways} ways looked for, jumps:{(Jumps == "" ? " none" : Jumps)}");

    /// <summary>The last stop before the position changes. VailActor.MoveActor looks right, but the game has no call to it.</summary>
    [HarmonyPatch(typeof(VailActor.MoveState), nameof(VailActor.MoveState.Move))]
    internal static class MovePatch
    {
        private static bool Prefix(VailActor actor)
        {
            if (!Active || _actor is null || actor is null || actor.Pointer != _actor.Pointer)
                return true;
            Steps++;
            return false;
        }
    }
}
