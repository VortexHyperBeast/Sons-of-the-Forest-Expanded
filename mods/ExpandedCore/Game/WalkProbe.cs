using Pathfinding;
using Sons.Ai.Vail;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// For tests: one character walks in several ways after each other. Each way changes one thing, so that the answers tell the possible causes apart when somebody
/// who is led stands still. <see cref="WalkTrace"/> writes down what the game does meanwhile.
/// </summary>
internal static class WalkProbe
{
    private enum Way
    {
        /// <summary>As all features did it up to now.</summary>
        Held,
        /// <summary>Is it our interrupting? Told without ending what he does.</summary>
        NotInterrupted,
        /// <summary>Does the game only move somebody who has an action? Told in the middle of one of his own.</summary>
        WithinAction,
        /// <summary>Is it the search? The game's own mover gets our points, and nobody cancels its search.</summary>
        OurPoints,
        /// <summary>Is it the gate? His mind is free.</summary>
        Free,
        /// <summary>What everybody uses now: the mod moves him.</summary>
        LedByUs,
    }

    private const float Seconds = 6f;
    private const float WaitsForAction = 10f;
    private const float Speed = 4f;

    private sealed class Run
    {
        public VailActor Actor;
        public int Id;
        public Creatures.Gate Before;
        public int Turn = -1;
        public bool Told;
        public float ToldAt, Until;
        public Vector3 From, Goal, Last;
        public bool HadWay, Waited, HadAction;
        public float Pace, Metres;
        public ABPath Path;
        public bool Over;
        public float Led = float.NegativeInfinity;
        public readonly List<string> Found = new();
    }

    private static readonly Way[] Ways = Enum.GetValues<Way>();
    private static Run _run;

    public static void Reset()
    {
        Creatures.Moved -= Step;
        _run = null;
    }

    public static string Begin(string who)
    {
        var me = LocalPlayer.Transform.position;
        VailActor nearest = null;
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || actor.IsDead() || Vector3.Distance(actor.transform.position, me) > 60f)
                continue;
            var fits = who switch { "kelvin" => actor.TypeId == VailActorTypeId.Robby, "virginia" => actor.TypeId == VailActorTypeId.Virginia, _ => actor.ClassId == VailActorClassId.Cannibal && !Creatures.Holds(actor) };
            if (fits && (nearest == null || Vector3.Distance(actor.transform.position, me) < Vector3.Distance(nearest.transform.position, me)))
                nearest = actor;
        }

        if (nearest == null || !Creatures.Patched)
            return $"FAIL no {(who == "" ? "cannibal" : who)} within 60 m";
        Ends();
        _run = new Run { Actor = nearest, Id = nearest.UniqueId, Before = Creatures.GateOf(nearest) };
        Creatures.Moved += Step;
        return $"PASS {nearest.TypeId} {nearest.UniqueId} walks {Ways.Length} times";
    }

    /// <summary>Good when he comes along led by us. The other ways are only for finding out.</summary>
    public static string Result()
    {
        if (_run == null)
            return "FAIL no probe yet";
        return $"{(_run.Over && _run.Led > 6f ? "PASS" : "FAIL")} {string.Join("; ", _run.Found.DefaultIfEmpty("nothing yet"))}";
    }

    private static void Step()
    {
        var run = _run;
        if (run == null || run.Over || !Wild.HasBody(run.Actor, run.Id) || run.Actor.IsDead())
        {
            run?.Found.Add("he is gone");
            Ends();
            return;
        }

        var (now, actor) = (Time.realtimeSinceStartup, run.Actor);
        var place = actor.transform.position;
        if (run.Turn >= 0 && !run.Told)
        {
            // Waits for something he does by himself.
            if (actor._activeThought == null && now < run.Until)
                return;
            run.HadAction = actor._activeThought != null;
            Tell(run, now);
            return;
        }

        if (run.Turn >= 0)
        {
            WalkTrace.Sample(actor);
            run.HadWay |= actor._hasPath;
            run.Waited |= actor._waitingForPath;
            run.HadAction |= actor._activeThought != null;
            run.Pace = Math.Max(run.Pace, actor._currentAnimatorSpeed);
            run.Metres += Flat(place, run.Last);
            run.Last = place;
            if (run.Path != null && run.Path.IsDone())
                HandsOver(run);
            if (now < run.Until)
                return;
            Judge(run, place);
        }

        Next(run, place, now);
    }

    private static void Next(Run run, Vector3 place, float now)
    {
        Creatures.Free(run.Actor.Pointer);
        if (++run.Turn >= Ways.Length)
        {
            Ends();
            return;
        }

        for (var i = 0; i < 12; i++)
        {
            if (Wild.OnRing(place, 18f, 26f) is not { } goal)
                continue;
            run.Goal = goal;
            run.Told = false;
            if (Ways[run.Turn] == Way.WithinAction)
                run.Until = now + WaitsForAction;
            else
                Tell(run, now);
            return;
        }

        run.Found.Add("no ground to walk to");
        Ends();
    }

    private static void Tell(Run run, float now)
    {
        var (actor, way) = (run.Actor, Ways[run.Turn]);
        var place = actor.transform.position;
        (run.Told, run.ToldAt, run.Until, run.From, run.Last) = (true, now, now + Seconds, place, place);
        (run.HadWay, run.Waited, run.HadAction, run.Pace, run.Metres) = (false, false, way == Way.WithinAction && run.HadAction, 0f, 0f);
        WalkTrace.Watch(actor);
        if (way != Way.Free)
            Creatures.Hold(actor, (_, group, _) => Creatures.IsUrgent(group));
        if (way == Way.LedByUs)
        {
            Walks.Lead(actor, run.Goal, Speed, 1f, "probe");
            return;
        }

        if (way is Way.Held or Way.Free or Way.OurPoints)
            Creatures.StopsForWalk(actor);
        actor.SetupMoveToWorld(Creatures.How(Speed, 1f), run.Goal);
        if (way != Way.OurPoints)
            return;
        run.Path = ABPath.Construct(place, run.Goal, null);
        run.Path.nnConstraint.graphMask = actor.GetNavGraphMask();
        run.Path.Claim(actor);
        AstarPath.StartPath(run.Path, false);
    }

    /// <summary>What the game does with a way it found. Its own search is only forgotten: cancelled, it reports an error, and that ends the walk (round of test-run420).</summary>
    private static void HandsOver(Run run)
    {
        var (actor, path) = (run.Actor, run.Path);
        run.Path = null;
        if (!path.error && path.vectorPath.Count > 1)
        {
            actor._waitingForPath = false;
            actor._pathNodes.Clear();
            foreach (var point in path.vectorPath)
                actor._pathNodes.Add(point);
            actor._moveToTargetLastPos = run.Goal;
            WalkTrace.Note(actor.Pointer, $"our {path.vectorPath.Count} points");
            actor.StartPathMove();
        }
        else
        {
            WalkTrace.Note(actor.Pointer, $"no points: {path.errorLog}");
        }

        path.Release(actor, false);
    }

    private static void Judge(Run run, Vector3 place)
    {
        var way = Ways[run.Turn];
        var nearer = Flat(run.From, run.Goal) - Flat(place, run.Goal);
        if (way == Way.LedByUs)
            run.Led = nearer;
        var text = FormattableString.Invariant($"{way}: {nearer:0.0} of {Flat(run.From, run.Goal):0} m nearer, went {run.Metres:0.0} m, {(run.HadWay ? "had a way" : "never had a way")}, {(run.Waited ? "looked for one" : "never looked for one")}, {(run.HadAction ? "had an action" : "no action")}, pace up to {run.Pace:0.0}");
        if (way == Way.LedByUs)
            text += $", {Walks.Steps(run.Actor)}";
        run.Found.Add(text);
        CoreLog.Info($"walks: probe {run.Actor.TypeId}, {text}");
        WalkTrace.End(way.ToString());
        run.Path?.Release(run.Actor, false);
        run.Path = null;
    }

    private static void Ends()
    {
        Creatures.Moved -= Step;
        if (_run == null || _run.Over)
            return;
        _run.Over = true;
        if (_run.Actor == null)
            return;
        Creatures.Free(_run.Actor.Pointer);
        if (_run.Before != null)
            Creatures.Hold(_run.Actor, _run.Before);
    }

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
}
