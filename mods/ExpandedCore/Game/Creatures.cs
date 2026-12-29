using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using Sons.Ai.Vail;
using Sons.Animation.Mae;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Two places in the game's own work that several features share, such as <see cref="Ziplines"/>, <see cref="Bears"/> and <see cref="Kelvin"/>: before a character begins an action,
/// and after all characters have moved and their animations are done. Both cost nothing while no rider and no bear is near.
/// </summary>
internal static class Creatures
{
    /// <summary>Says whether somebody may begin this action. While he may not, he goes on with what he does.</summary>
    public delegate bool Gate(VailActor actor, Group group, Thought thought);

    private static readonly Dictionary<IntPtr, Gate> Gates = new();
    private static readonly SafeMode Safe = new();
    private static long _hooked;
    private static double _waited;

    /// <summary>ms of the time given by <see cref="TakeHooked"/> in which the thread did not run.</summary>
    public static double Waited { get; private set; }

    /// <summary>For a gate, only while it is asked: what the action is about, or null.</summary>
    public static IStimuli About { get; private set; }

    /// <summary>For a gate that says no: otherwise he asks again in every frame.</summary>
    public static bool Refuse(VailActor actor, Group group, float seconds = 3f)
    {
        if (actor._cooldowns is { } rests)
            rests[group] = Time.time + seconds;
        return false;
    }

    /// <summary>This mod gives the order itself, so no gate is asked.</summary>
    private static bool _ours;

    public static bool Patched { get; private set; }

    /// <summary>After all characters of this frame are where they belong.</summary>
    public static event Action Moved;

    public static void Patch(HarmonyLib.Harmony harmony)
    {
        HarmonyMethod Mine(string name) => new(typeof(Creatures).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));
        try
        {
            var gate = Mine(nameof(BeforeAction));
            gate.priority = HarmonyLib.Priority.First;
            harmony.Patch(AccessTools.Method(typeof(VailActor), nameof(VailActor.PerformAction)) ?? throw new MissingMethodException("PerformAction"), gate);
            harmony.Patch(AccessTools.Method(typeof(VailActorManager), nameof(VailActorManager.LateUpdate)) ?? throw new MissingMethodException("LateUpdate"), postfix: Mine(nameof(AfterMoves)));
            Patched = true;
        }
        catch (Exception e)
        {
            CoreLog.Fail($"characters: bears, riders, traders and Kelvin cannot be steered: {e}");
        }
    }

    public static long TakeHooked()
    {
        var took = _hooked;
        (_hooked, Waited, _waited) = (0, _waited, 0);
        return took;
    }

    public static void Reset()
    {
        Gates.Clear();
        Walks.Reset();
        WalkProbe.Reset();
        Safe.Reset();
    }

    public static void Hold(VailActor actor, Gate gate) => Gates[actor.Pointer] = gate;

    public static void Free(IntPtr actor)
    {
        Gates.Remove(actor);
        Walks.End(actor);
    }

    public static bool Holds(VailActor actor) => Gates.ContainsKey(actor.Pointer);

    /// <summary>Being hit, falling and dying.</summary>
    public static bool IsUrgent(Group group) => group._priorityValue?._id is "VeryHigh" or "Critical";

    /// <returns>True when he does it.</returns>
    public static bool Tell(VailActor actor, Group group, Thought thought, IStimuli stimuli, string feature, string what)
    {
        _ours = true;
        try
        {
            Orders.Told(actor, feature, what);
            actor.PerformAction(group, stimuli, thought, false);
        }
        finally
        {
            _ours = false;
        }

        var active = actor._activeThought;
        return active != null && active.Pointer == thought.Pointer;
    }

    /// <summary>
    /// Walks or runs to a place. His mind may choose something else, unless a gate is closed. The game goes first; if it does not move him, <see cref="Walks"/> does.
    /// Whoever leads somebody says it again every 2 s or so while he <see cref="Stands"/>.
    /// </summary>
    public static void Walk(VailActor actor, Vector3 to, float speed, float stopAt, string feature)
    {
        Orders.Told(actor, feature, $"walk to {to.x:0} {to.y:0} {to.z:0}");
        if (Walks.Begin(actor, to, null, speed, stopAt, feature))
            return;
        StopsForWalk(actor);
        actor.SetupMoveToWorld(How(speed, stopAt), to);
    }

    /// <summary>Runs after somebody. The path changes when he moves.</summary>
    public static void Follow(VailActor actor, Transform who, float speed, float stopAt, string feature)
    {
        Orders.Told(actor, feature, "follow");
        if (Walks.Begin(actor, who.position, who, speed, stopAt, feature))
            return;
        StopsForWalk(actor);
        actor.SetupMoveToTarget(How(speed, stopAt), who, false);
    }

    /// <summary>He was told to walk and neither walks nor looks for a way.</summary>
    public static bool Stands(VailActor actor) => !Walks.Goes(actor) && (!actor._hasMoveToTarget || actor._moveToTarget == null || (!actor._hasPath && !actor._waitingForPath));

    /// <summary>He came as near as the walkable ground goes: metres from there to the goal, otherwise null. Many places next to walls, trees and rocks are like that.</summary>
    public static float? EndsShort(VailActor actor) => Walks.EndsShort(actor);

    /// <summary>Where he walks to, by the game or by us, null when he stands.</summary>
    public static Vector3? GoalOf(VailActor actor) => Walks.GoalOf(actor) ?? (actor._hasMoveToTarget && actor._moveToTarget != null ? actor._moveToTarget.position : null);

    /// <summary>For logs and tests: how a walk that this mod ordered goes on.</summary>
    public static string WhyNot(VailActor actor) => Walks.Describe(actor) ?? (actor._hasPath ? "walks" : actor._waitingForPath ? "looks for a way" : "has no way");

    public static MoveToParams How(float speed, float stopAt) =>
        new() { Speeds = SpeedRangeSet.Convert(speed), StopMinDistance = stopAt, StopMaxDistance = stopAt, MaxPathEndDistance = 5f };

    public static void StopsForWalk(VailActor actor)
    {
        if (actor._waitingForPath)
            actor.CancelFindPath();
        actor.InterruptCurrentAction(InterruptReason.Unknown);
    }

    public static Gate GateOf(VailActor actor) => Gates.GetValueOrDefault(actor.Pointer);

    private static bool BeforeAction(VailActor __instance, Group group, IStimuli stimuli, Thought thought)
    {
        if (_ours || Gates.Count == 0 || group == null || !Gates.TryGetValue(__instance.Pointer, out var gate))
            return true;
        try
        {
            About = stimuli;
            var may = gate(__instance, group, thought);
            if (!may)
                WalkTrace.Note(__instance.Pointer, "refused");
            return may;
        }
        catch (Exception e)
        {
            Failed(e);
            return true;
        }
        finally
        {
            About = null;
        }
    }

    private static void AfterMoves()
    {
        if ((Moved == null && !Walks.Any) || Safe.Off)
            return;
        var start = Stopwatch.GetTimestamp();
        var mark = LongFrameProbe.Mark();
        try
        {
            // Kelvin's body is put behind the one who pulls him after that one moved.
            Walks.Step();
            Moved?.Invoke();
        }
        catch (Exception e)
        {
            Failed(e);
        }

        var took = Stopwatch.GetTimestamp() - start;
        _hooked += took;
        if (took > Stopwatch.Frequency / 1000)
            _waited += LongFrameProbe.WaitedSince(mark, took * 1000.0 / Stopwatch.Frequency);
    }

    // ---- tests ----

    public static string Test(string text)
    {
        if (BoltNetwork.isClient)
            return "FAIL only the host leads anybody";
        return text.Trim() switch
        {
            "probe" => WalkProbe.Begin(""),
            "probe kelvin" => WalkProbe.Begin("kelvin"),
            "probe virginia" => WalkProbe.Begin("virginia"),
            "probed" => WalkProbe.Result(),
            "status" => Walks.Test(),
            _ => "FAIL core walks probe, probe kelvin, probe virginia, probed, status",
        };
    }

    private static void Failed(Exception e)
    {
        CoreLog.Fail($"characters: {e}");
        if (Safe.Error(Time.realtimeSinceStartup))
            CoreLog.Fail("characters: too many errors, off until the main menu");
    }
}
