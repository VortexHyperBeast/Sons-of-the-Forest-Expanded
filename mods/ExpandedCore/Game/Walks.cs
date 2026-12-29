using Endnight.Environment;
using Endnight.Utilities;
using Pathfinding;
using Sons.Ai.Vail;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Whoever is led by <see cref="Creatures.Walk"/> while his own mind may begin nothing often got no way from the game and stood still
/// (Kelvin, traders, allies and zipline riders in the rounds of test-run352 and 420; <see cref="WalkProbe"/> looks for the cause). The game goes first; if it does not move him, he is led along
/// a way of our own: asked from the same map of walkable ground, with the game's own walking animation. The cause is written to the log once per walk.
/// </summary>
internal static class Walks
{
    private const float ForgottenAfter = 45f; // Nobody asked for this walk any more.
    private const float OtherThings = 4f; // Does something of his own for so long: the walk is over.
    private const float AsksAgain = 2f;
    private const float LooksWhere = 0.7f;
    private const float Turns = 400f;
    private const float OffGround = 1.2f;
    private const float LastSteps = 6f;
    private const int MostLines = 40;

    private sealed class Walk
    {
        public VailActor Actor;
        public int Id;
        public Vector3 To;
        public Transform Whom;
        public float Speed, StopAt;
        public string Feature;
        public float AskedAt; // By the feature.
        public Vector3 From, Last;
        public float MovedAt, IdleAt;
        public bool Ours;
        public ABPath Path;
        public Vector3 PathTo;
        public int Fails; // Searches without a way after each other.
        public float PathAt = -99f;
        public PathWalk Way;
        public float Short; // The way ends so far from the goal.
        public float Stepped, Went; // His own steps, and what became of them.
    }

    private static readonly Dictionary<IntPtr, Walk> All = new();
    private static readonly List<IntPtr> Gone = new();
    private static readonly HashSet<int> Learned = new(); // The game did not move them before: no waiting next time.
    private static int _lines;

    public static bool Any => All.Count > 0;

    /// <summary>For tests and the log.</summary>
    public static int Begun { get; private set; }
    public static int Taken { get; private set; }
    public static int Arrived { get; private set; }

    public static void Reset()
    {
        All.Clear();
        Learned.Clear();
        (_lines, Begun, Taken, Arrived) = (0, 0, 0, 0);
    }

    /// <summary>Led by us, and he gets nearer or looks for his way.</summary>
    public static bool Goes(VailActor actor) => All.TryGetValue(actor.Pointer, out var walk) && walk.Id == actor.UniqueId && walk.Ours && (walk.Way == null ? walk.Fails < 2 : !walk.Way.Over);

    public static Vector3? GoalOf(VailActor actor) => Goes(actor) ? All[actor.Pointer].To : null;

    /// <summary>We led him as near as the walkable ground goes: metres from there to the goal. Null while he still gets nearer.</summary>
    public static float? EndsShort(VailActor actor) =>
        All.TryGetValue(actor.Pointer, out var walk) && walk.Id == actor.UniqueId && walk.Ours && walk.Short > 0f && (walk.Way == null ? walk.Fails > 0 : walk.Way.Over) ? walk.Short : null;

    /// <summary>Null when the game leads him.</summary>
    public static string Describe(VailActor actor)
    {
        if (!All.TryGetValue(actor.Pointer, out var walk) || !walk.Ours)
            return null;
        if (walk.Way == null)
            return walk.Fails > 0 ? $"led by us, no way found {walk.Fails} times" : "led by us, looks for a way";
        return walk.Way.Over ? FormattableString.Invariant($"led by us, came as near as he can, way ends {walk.Short:0.0} m from the goal") : "led by us";
    }

    /// <summary>For tests: whether his own steps carry him, or whether we push him and his feet slide.</summary>
    public static string Steps(VailActor actor) =>
        All.TryGetValue(actor.Pointer, out var walk) && walk.Went > 0f ? FormattableString.Invariant($"{Describe(actor)}, his own steps made {walk.Stepped:0.0} of {walk.Went:0.0} m") : $"{Describe(actor) ?? "not led by us"}, no step yet";

    public static void End(IntPtr actor)
    {
        if (!All.Remove(actor, out var walk))
            return;
        Drop(walk);
        if (walk.Ours && Wild.HasBody(walk.Actor, walk.Id))
            Stand(walk.Actor);
    }

    /// <returns>True when he is already led there by us, so the game needs no new order.</returns>
    public static bool Begin(VailActor actor, Vector3 to, Transform whom, float speed, float stopAt, string feature)
    {
        var now = Time.time;
        if (!All.TryGetValue(actor.Pointer, out var walk) || walk.Id != actor.UniqueId)
        {
            var place = actor.transform.position;
            All[actor.Pointer] = walk = new Walk { Actor = actor, Id = actor.UniqueId, From = place, Last = place, MovedAt = now, IdleAt = now };
            Begun++;
        }

        if (Flat(walk.To, to) > 1f)
            walk.Short = 0f;
        (walk.To, walk.Whom, walk.Speed, walk.StopAt, walk.Feature, walk.AskedAt) = (to, whom, speed, stopAt, feature, now);
        if (!walk.Ours && Learned.Contains(walk.Id))
            Take(walk, now);
        return walk.Ours;
    }

    /// <summary>For tests: without waiting for the game.</summary>
    public static void Lead(VailActor actor, Vector3 to, float speed, float stopAt, string feature)
    {
        Learned.Add(actor.UniqueId);
        Begin(actor, to, null, speed, stopAt, feature);
    }

    /// <summary>After all characters of this frame are where they belong.</summary>
    public static void Step()
    {
        var (now, seconds) = (Time.time, Math.Min(Time.deltaTime, 0.1f));
        if (seconds <= 0f)
            return;
        Gone.Clear();
        foreach (var (key, walk) in All)
        {
            if (!Step(walk, now, seconds))
                Gone.Add(key);
        }

        foreach (var key in Gone)
            End(key);
    }

    /// <returns>False when the walk is over.</returns>
    private static bool Step(Walk walk, float now, float seconds)
    {
        var actor = walk.Actor;
        if (!Wild.HasBody(actor, walk.Id) || now - walk.AskedAt > ForgottenAfter || actor.IsDead() || actor.IsDying())
            return false;
        var place = actor.transform.position;
        if (walk.Whom != null)
            walk.To = walk.Whom.position;
        if (Flat(place, walk.To) <= walk.StopAt + 0.1f)
        {
            Arrived++;
            return false;
        }

        // Being hit, falling, or an action his gate let through.
        if (actor._activeThought != null || LegShots.IsFalling(actor))
        {
            (walk.From, walk.Last, walk.MovedAt) = (place, place, now);
            return now - walk.IdleAt < OtherThings;
        }

        walk.IdleAt = now;
        if (!walk.Ours)
        {
            if (Flat(place, walk.From) > PathWalk.Headway)
                (walk.From, walk.MovedAt) = (place, now);
            else if (now - walk.MovedAt > PathWalk.Patience)
                Take(walk, now);
            walk.Last = place;
            return true;
        }

        Ask(walk, place, now);
        if (walk.Way == null || walk.Way.Over)
        {
            walk.Last = place;
            return true;
        }

        Move(walk, actor, place, seconds);
        return true;
    }

    private static void Take(Walk walk, float now)
    {
        var actor = walk.Actor;
        if (Learned.Add(walk.Id) && _lines++ < MostLines)
            CoreLog.Info(FormattableString.Invariant($"walks: {walk.Feature}: the game does not move {actor.TypeId} {walk.Id}, {Flat(walk.From, walk.To):0} m to go: {Why(actor)}. We lead him"));
        walk.Ours = true;
        Taken++;
        if (actor._waitingForPath)
            actor.CancelFindPath();
        // Ends the game's own try, so that nobody pulls him two ways.
        actor.InterruptCurrentAction(InterruptReason.Unknown);
    }

    /// <summary>What the game knows about his way, to find out why he stands.</summary>
    public static string Why(VailActor actor)
    {
        var path = actor._seeker == null ? null : actor._seeker.GetCurrentPath();
        return FormattableString.Invariant($"way {actor._hasPath}, looks for one {actor._waitingForPath}, goal {actor._hasMoveToTarget}, pace {actor._currentAnimatorSpeed:0.0}, state {actor.GetState()?._name}, does {actor._activeGroup?._name ?? "nothing"}, last search {(path == null ? "none" : $"{path.CompleteState} {path.errorLog} with {path.vectorPath?.Count ?? 0} corners")}");
    }

    private static void Ask(Walk walk, Vector3 place, float now)
    {
        if (walk.Path is { } asked)
        {
            if (!asked.IsDone())
                return;
            var corners = new List<(float, float, float)>();
            if (asked.error)
            {
                walk.Fails++;
                if (_lines++ < MostLines)
                    CoreLog.Info($"walks: {walk.Feature}: no way for {walk.Actor.TypeId} {walk.Id}: {asked.errorLog}");
            }
            else
            {
                // Straightens it, as for the game's own ways.
                if (walk.Actor._seeker != null)
                    walk.Actor._seeker.PostProcess(asked);
                // The first corner is where he was when he asked.
                for (var i = 1; i < asked.vectorPath.Count; i++)
                    corners.Add((asked.vectorPath[i].x, asked.vectorPath[i].y, asked.vectorPath[i].z));
                var end = asked.vectorPath.Count == 0 ? place : asked.vectorPath[asked.vectorPath.Count - 1];
                walk.Short = Flat(end, walk.To);
                // The map of walkable ground has holes around posts and walls. The last steps go straight if nothing is in the way.
                if (walk.Short is > 0.5f and < LastSteps && Mathf.Abs(end.y - walk.To.y) < 1.5f
                    && !UnityEngine.Physics.Linecast(end + Vector3.up * 0.9f, walk.To + Vector3.up * 0.9f, ProjectSettings.StandableLayerMask(), QueryTriggerInteraction.Ignore))
                {
                    corners.Add((walk.To.x, walk.To.y, walk.To.z));
                    walk.Short = 0f;
                }

                walk.Fails = corners.Count == 0 ? walk.Fails + 1 : 0;
            }

            Drop(walk);
            walk.Way = corners.Count == 0 ? null : new PathWalk(corners);
            return;
        }

        var old = now - walk.PathAt;
        var moved = Vector3.Distance(walk.PathTo, walk.To) > 1f;
        if (old < (moved && walk.Way != null ? LooksWhere : AsksAgain) || (!moved && walk.Way is { Over: false }))
            return;
        (walk.PathAt, walk.PathTo) = (now, walk.To);
        var path = ABPath.Construct(place, walk.To, null);
        path.nnConstraint = new PathNNConstraint { graphMask = walk.Actor.GetNavGraphMask(), constrainWalkability = true, walkable = true, constrainArea = true, constrainDistance = true };
        // As near as he can get, instead of nothing.
        path.calculatePartial = true;
        path.Claim(walk.Actor);
        walk.Path = path;
        AstarPath.StartPath(path);
    }

    private static void Drop(Walk walk)
    {
        if (walk.Path is { } path)
            path.Release(walk.Actor);
        walk.Path = null;
    }

    private static void Move(Walk walk, VailActor actor, Vector3 place, float seconds)
    {
        var stepped = Flat(place, walk.Last);
        var metres = PathWalk.Pace(stepped, walk.Speed, seconds);
        (walk.Stepped, walk.Went) = (walk.Stepped + Math.Min(stepped, metres), walk.Went + metres);
        // From where we left him: his own steps go where he looks, not along the way. Unless something else moved him.
        var from = stepped > MathF.Max(1f, 3f * walk.Speed * seconds) ? place : walk.Last;
        var (x, z) = walk.Way.Step(from.x, from.z, metres);
        var to = new Vector3(x, place.y, z);
        var ground = TerrainUtilities.GetTerrainHeight(to);
        // On a floor or a bridge the way is above the terrain, in a cave below it.
        to.y = Mathf.Abs(place.y - ground) < OffGround && Mathf.Abs(walk.Way.Height - ground) < 3f * OffGround ? ground : Mathf.MoveTowards(place.y, walk.Way.Height, walk.Speed * seconds);
        var way = to - from;
        way.y = 0f;
        var turn = way.sqrMagnitude < 1e-6f ? actor.transform.rotation : Quaternion.RotateTowards(actor.transform.rotation, Quaternion.LookRotation(way), Turns * seconds);
        actor.SetPositionAndRotation(to, turn, true);
        walk.Last = to;
        Pace(actor, walk.Speed);
    }

    /// <summary>The animation. The game's own note of it stays at 0, so the game does not write it back.</summary>
    private static void Pace(VailActor actor, float speed)
    {
        if (actor._animator is { } animator && animator != null && actor._speedFloatParam is var pace && pace.Exists)
            animator.SetFloat(pace.Id, speed);
    }

    private static void Stand(VailActor actor) => Pace(actor, actor._currentAnimatorSpeed);

    // ---- tests ----

    public static string Test() => $"INFO walks begun {Begun}, led by us {Taken}, arrived {Arrived}, now {(All.Count == 0 ? "nobody" : string.Join(" | ", All.Values.Select(Line)))}";

    private static string Line(Walk walk)
    {
        var left = Wild.HasBody(walk.Actor, walk.Id) ? Flat(walk.Actor.transform.position, walk.To) : -1f;
        var how = !walk.Ours ? "by the game" : walk.Way == null ? "asks for a way" : "led by us";
        return FormattableString.Invariant($"{walk.Feature} {walk.Id}, {left:0} m to go, {how}");
    }

    private static float Flat(Vector3 a, Vector3 b)
    {
        var (x, z) = (a.x - b.x, a.z - b.z);
        return MathF.Sqrt(x * x + z * z);
    }
}
