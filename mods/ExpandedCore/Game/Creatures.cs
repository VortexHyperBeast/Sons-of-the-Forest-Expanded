using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using Pathfinding;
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
            harmony.Patch(AccessTools.Method(typeof(VailActor), nameof(VailActor.FindPath)) ?? throw new MissingMethodException("FindPath"), Mine(nameof(BeforePath)), Mine(nameof(AfterPath)));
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
        Led.Clear();
        Searches.Clear();
        _probe = null;
        Safe.Reset();
    }

    public static void Hold(VailActor actor, Gate gate) => Gates[actor.Pointer] = gate;

    public static void Free(IntPtr actor)
    {
        Gates.Remove(actor);
        Led.Remove(actor);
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
    /// Walks or runs to a place. His mind may choose something else, unless a gate is closed. Told again to go to the same place because he still stands,
    /// he first may end his way anywhere, and then this mod looks for his way itself.
    /// </summary>
    public static void Walk(VailActor actor, Vector3 to, float speed, float stopAt, string feature)
    {
        var stood = Led.TryGetValue(actor.Pointer, out var before) && before.Id == actor.UniqueId && before.Feature == feature && Vector3.Distance(before.To, to) < 6f
            && Time.realtimeSinceStartup - before.ToldAt is > 1f and < 30f && Vector3.Distance(before.From, actor.transform.position) < 1.5f;
        Walk(actor, to, speed, stopAt, feature, stood ? Math.Min(before.Tries + 1, 2) : 0);
    }

    private static void Walk(VailActor actor, Vector3 to, float speed, float stopAt, string feature, int tries)
    {
        Lead(actor, feature, $"walk to {to.x:0} {to.y:0} {to.z:0}");
        var led = Led[actor.Pointer];
        (led.From, led.To, led.ToldAt, led.Tries) = (actor.transform.position, to, Time.realtimeSinceStartup, tries);
        actor.SetupMoveToWorld(How(speed, stopAt, tries > 0 ? 0f : 5f), to);
        if (tries > 1)
            SearchesHimself(actor, to);
    }

    /// <summary>Runs after somebody. The path changes when he moves.</summary>
    public static void Follow(VailActor actor, Transform who, float speed, float stopAt, string feature)
    {
        Lead(actor, feature, "follow");
        actor.SetupMoveToTarget(How(speed, stopAt, 5f), who, false);
    }

    /// <summary>He was told to walk and neither walks nor looks for a way.</summary>
    public static bool Stands(VailActor actor) => !actor._hasMoveToTarget || actor._moveToTarget == null || (!actor._hasPath && !actor._waitingForPath);

    /// <summary>For logs and tests: how a walk that this mod ordered goes on.</summary>
    public static string WhyNot(VailActor actor)
    {
        var how = actor._hasPath ? "walks" : actor._waitingForPath ? "looks for a way" : "has no way";
        return !Led.TryGetValue(actor.Pointer, out var led) ? how
            : $"{how}{(led.Fails > 0 ? $", {led.Fails} times ended by {led.Why}" : "")}{(led.Tries > 0 ? $", try {led.Tries + 1}" : "")}{(led.Own != null ? $", our own way: {led.Own}" : "")}";
    }

    /// <param name="mayEnd">So far from the goal, 0 = anywhere.</param>
    private static MoveToParams How(float speed, float stopAt, float mayEnd) =>
        new() { Speeds = SpeedRangeSet.Convert(speed), StopMinDistance = stopAt, StopMaxDistance = stopAt, MaxPathEndDistance = mayEnd };

    private static void Lead(VailActor actor, string feature, string what)
    {
        if (actor._waitingForPath)
            actor.CancelFindPath();
        Orders.Told(actor, feature, what);
        actor.InterruptCurrentAction(InterruptReason.Unknown);
        Led.TryGetValue(actor.Pointer, out var led);
        if (led == null || led.Feature != feature || led.Id != actor.UniqueId)
            Led[actor.Pointer] = new Walker { Feature = feature, Id = actor.UniqueId };
    }

    // ---- the ways of cannibals ----

    /// <summary>Somebody whom this mod told to walk.</summary>
    private sealed class Walker
    {
        public string Feature;
        public int Id;
        public int Fails;
        public InterruptReason Why;
        public Vector3 From, To;
        public float ToldAt = float.NegativeInfinity;
        public int Tries; // 1: the way may end anywhere, 2: we look for it.
        public string Own;
    }

    private static readonly Dictionary<IntPtr, Walker> Led = new();
    private static WorldSimActor _passing;
    private static float _passingEnds;
    private static bool _worldPaths; // Only the probe: as the game does it.

    /// <summary>
    /// Cannibals who are not in a fight go along the paths of the island, and such a way first leads to the next path. Its end is then far from the place we sent him to,
    /// and the game drops the way again. It spares those who are only passing through, so whoever we lead is one of them while he looks for his way.
    /// </summary>
    private static void BeforePath(VailActor __instance)
    {
        if (Led.Count == 0 || _worldPaths || !Led.ContainsKey(__instance.Pointer))
            return;
        try
        {
            PassedThrough();
            // With an action of his own he is no longer on our way.
            if (__instance._activeThought != null || __instance._worldSimActor is not { } data)
                return;
            (_passing, _passingEnds) = (data, data._lifetimeEndHours);
            data._lifetimeEndHours = 1e6f;
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static void AfterPath() => PassedThrough();

    private static void PassedThrough()
    {
        if (_passing == null)
            return;
        _passing._lifetimeEndHours = _passingEnds;
        _passing = null;
    }

    /// <summary>A way this mod asked for.</summary>
    private sealed record Search(VailActor Actor, int Id, ABPath Path, Vector3 To, float Since);

    private static readonly List<Search> Searches = new();

    private static void SearchesHimself(VailActor actor, Vector3 to)
    {
        if (AstarPath.active == null || Searches.Any(s => s.Actor.Pointer == actor.Pointer))
            return;
        var path = ABPath.Construct(actor.transform.position, to, null);
        path.nnConstraint.graphMask = actor.GetNavGraphMask();
        path.Claim(actor); // Otherwise it is used again for somebody else before we read it.
        AstarPath.StartPath(path, false);
        Searches.Add(new Search(actor, actor.UniqueId, path, to, Time.realtimeSinceStartup));
    }

    /// <summary>What the game does with a way it found, without its own search.</summary>
    private static void TakeWays()
    {
        for (var i = Searches.Count - 1; i >= 0; i--)
        {
            var search = Searches[i];
            var late = Time.realtimeSinceStartup - search.Since > 5f;
            if (!search.Path.IsDone() && !late)
                continue;
            Searches.RemoveAt(i);
            var actor = search.Actor;
            if (!Wild.HasBody(actor, search.Id) || !Led.TryGetValue(actor.Pointer, out var led))
            {
                search.Path.Release(actor, false);
                continue;
            }

            var points = search.Path.vectorPath;
            var before = led.Own;
            if (late || search.Path.error || points == null || points.Count < 2)
            {
                led.Own = late ? "took too long" : $"none, {search.Path.errorLog}";
            }
            else if (actor._hasPath || actor.IsDead() || actor._activeThought != null || !actor._hasMoveToTarget || Vector3.Distance(led.To, search.To) > 1f)
            {
                led.Own = "not needed";
            }
            else
            {
                if (actor._waitingForPath)
                    actor.CancelFindPath();
                var nodes = actor._pathNodes;
                nodes.Clear();
                foreach (var point in points)
                    nodes.Add(point);
                actor._moveToTargetLastPos = actor._moveToTarget != null ? actor._moveToTarget.position : search.To;
                actor.StartPathMove();
                led.Own = FormattableString.Invariant($"{points.Count} points, ends {Vector3.Distance(points[points.Count - 1], search.To):0.0} m from the goal");
            }

            if (led.Own != before)
                CoreLog.Info($"walks: {actor.TypeId} {search.Id} led by {led.Feature}, our own way: {led.Own}");
            search.Path.Release(actor, false);
        }
    }

    /// <summary>The game ended a walk: no way, a way that ends too far off, no progress.</summary>
    public static void WalkEnded(VailActor actor, InterruptReason reason)
    {
        if (Led.Count == 0 || !Led.TryGetValue(actor.Pointer, out var led) || led.Id != actor.UniqueId)
            return;
        led.Fails++;
        if (led.Why == reason)
            return;
        led.Why = reason;
        CoreLog.Info($"walks: {actor.TypeId} {led.Id} led by {led.Feature}: ended by {reason}");
    }

    private static bool BeforeAction(VailActor __instance, Group group, IStimuli stimuli, Thought thought)
    {
        if (_ours || Gates.Count == 0 || group == null || !Gates.TryGetValue(__instance.Pointer, out var gate))
            return true;
        try
        {
            About = stimuli;
            return gate(__instance, group, thought);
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
        PassedThrough(); // Only if the game threw an error in between.
        if ((Moved == null && Searches.Count == 0) || Safe.Off)
            return;
        var start = Stopwatch.GetTimestamp();
        var mark = LongFrameProbe.Mark();
        try
        {
            if (Searches.Count > 0)
                TakeWays();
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

    /// <summary>Lets one cannibal walk in several ways, so that one run shows which of them the game takes.</summary>
    private sealed class Probe
    {
        public VailActor Actor;
        public int Id;
        public int Turn = -1;
        public float Until;
        public Vector3 From;
        public Vector3 Goal;
        public bool HadPath;
        public readonly List<string> Found = new();
        public readonly List<float> Gone = new();
        public bool Over;
    }

    private static readonly string[] Turns = { "along the island's paths, as the game does it", "straight", "straight, may end anywhere", "our own way", "straight, free to do something else" };
    private static Probe _probe;
    private const float ProbeSeconds = 5f;

    private static void ProbeStep()
    {
        var probe = _probe;
        var now = Time.realtimeSinceStartup;
        if (probe == null || probe.Over || !Wild.HasBody(probe.Actor, probe.Id))
        {
            ProbeEnds();
            return;
        }

        probe.HadPath |= probe.Turn >= 0 && probe.Actor._hasPath;
        if (now < probe.Until)
            return;
        var here = probe.Actor.transform.position;
        if (probe.Turn >= 0)
        {
            var gone = Vector3.Distance(probe.From, probe.Goal) - Vector3.Distance(here, probe.Goal);
            probe.Gone.Add(gone);
            probe.Found.Add(FormattableString.Invariant($"{Turns[probe.Turn]}: {gone:0.0} of {Vector3.Distance(probe.From, probe.Goal):0} m nearer, {(probe.HadPath ? "had a way" : "never had a way")}, {WhyNot(probe.Actor)}"));
            CoreLog.Info($"walks: probe {probe.Found[^1]}");
        }

        if (++probe.Turn >= Turns.Length)
        {
            ProbeEnds();
            return;
        }

        for (var i = 0; i < 12; i++)
        {
            if (Wild.OnRing(here, 18f, 26f) is not { } goal)
                continue;
            (probe.From, probe.Goal, probe.HadPath, probe.Until) = (here, goal, false, now + ProbeSeconds);
            Free(probe.Actor.Pointer);
            _worldPaths = probe.Turn == 0;
            if (probe.Turn < 4)
                Hold(probe.Actor, (_, group, _) => IsUrgent(group));
            Walk(probe.Actor, goal, 4f, 1f, "probe", probe.Turn is 2 or 3 ? probe.Turn - 1 : 0);
            return;
        }

        probe.Found.Add("no ground to walk to");
        ProbeEnds();
    }

    private static void ProbeEnds()
    {
        Moved -= ProbeStep;
        _worldPaths = false;
        if (_probe == null)
            return;
        if (_probe.Actor != null)
            Free(_probe.Actor.Pointer);
        _probe.Over = true;
    }

    public static string Test(string text)
    {
        if (BoltNetwork.isClient)
            return "FAIL only the host leads anybody";
        switch (text.Trim())
        {
            case "probe":
                var me = TheForest.Utils.LocalPlayer.Transform.position;
                VailActor nearest = null;
                foreach (var actor in VailActorManager.GetActiveActors())
                {
                    if (actor != null && actor.ClassId == VailActorClassId.Cannibal && !actor.IsDead() && !Holds(actor) && Vector3.Distance(actor.transform.position, me) < 60f
                        && (nearest == null || Vector3.Distance(actor.transform.position, me) < Vector3.Distance(nearest.transform.position, me)))
                        nearest = actor;
                }

                if (nearest == null || !Patched)
                    return "FAIL no cannibal within 60 m";
                ProbeEnds();
                _probe = new Probe { Actor = nearest, Id = nearest.UniqueId };
                Moved += ProbeStep;
                var paths = VailWorldSimulation.Instance()._worldPaths;
                CoreLog.Info(FormattableString.Invariant($"walks: the island's paths: direct below {paths?._minDirectDistance:0} m, at most {paths?._maxMoveToPathDist:0} m to a path, at least {paths?._minDistOnPath:0} m on it; {nearest.TypeId} passes through: {nearest._worldSimActor?._lifetimeEndHours:0.0} h"));
                return $"PASS {nearest.TypeId} {nearest.UniqueId} walks {Turns.Length} times, {ProbeSeconds * Turns.Length:0} s";
            case "probed":
                if (_probe == null)
                    return "FAIL no probe yet";
                return $"{(_probe.Over && _probe.Gone.Count == Turns.Length && _probe.Gone[1] > 4f ? "PASS" : "FAIL")} {string.Join("; ", _probe.Found.DefaultIfEmpty("nothing yet"))}";
            case "status":
                return $"INFO {string.Join("; ", VailActorManager.GetActiveActors().ToArray().Where(a => a != null && Led.ContainsKey(a.Pointer)).Select(a => $"{a.TypeId} {a.UniqueId} by {Led[a.Pointer].Feature}: {WhyNot(a)}").DefaultIfEmpty("nobody is led"))}";
            default:
                return "FAIL core walks probe, probed, status";
        }
    }

    private static void Failed(Exception e)
    {
        CoreLog.Fail($"characters: {e}");
        if (Safe.Error(Time.realtimeSinceStartup))
            CoreLog.Fail("characters: too many errors, off until the main menu");
    }
}
