using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Sons.Ai;
using Sons.Ai.Vail;
using Sons.Gameplay;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Host only. Frees Kelvin and Virginia when they are stuck: new path, then a small hop, then to where they wanted to go.
/// The game has a first aid of its own (it stops a walk without progress and snaps to the ground next to it), but starts the same walk again and again.
/// </summary>
internal sealed class Rescue : IFeature
{
    private const string SpotsName = "badspots";
    private const float LookEvery = 1f; // Both of them in turn, so each one every two seconds.
    private const float FollowDistance = 25f; // Nearer he may just be resting.
    private const float SamePlayer = 3f;
    private const float ArrivedDistance = 3f;
    private const float UnderGround = 3f;
    private const float NoFloorWithin = 60f;
    private const float OffGround = 0.3f;
    private const float SeenDistance = 40f;
    private const float WaitUnseen = 10f;
    private const float ExplainEvery = 4f;

    private static readonly HashSet<string> Riding = new() { "InGolfCart", "OnRaft" };
    private static readonly HashSet<string> Free = new() { "World", "Swimming", "Drowning" };

    /// <summary>The game types this uses, see CharacterLog.Warm.</summary>
    public static readonly Type[] GameTypes =
    {
        typeof(Robby), typeof(AiUtilities), typeof(AstarPath), typeof(Pathfinding.NNConstraint), typeof(Pathfinding.NNInfo), typeof(Pathfinding.GraphNode),
        typeof(Pathfinding.GraphMask), typeof(Endnight.Utilities.PlayerLocation), typeof(Endnight.Environment.TerrainUtilities), typeof(Sons.Physics.WaterUtilities),
        typeof(ProjectSettings), typeof(Physics), typeof(RaycastHit),
    };

    public static readonly Companion[] Companions = { new("Kelvin", VailActorTypeId.Robby), new("Virginia", VailActorTypeId.Virginia) };

    private static bool _ownInterrupt;

    private BadSpots _spots;
    private WorldData _spotsOf;
    private float _nextLook;
    private int _turn;

    /// <summary>One of the two, and what is going on with it.</summary>
    internal sealed class Companion
    {
        public readonly string Name;
        public readonly VailActorTypeId Type;
        public readonly StuckWatch Watch = new();
        public readonly List<string> Steps = new();
        public VailActor Actor;
        public Robby Robby;
        public Vector3? FailedGoal;
        public float FailedAt = float.NegativeInfinity;
        public float LookedAt = float.NegativeInfinity;
        public float DueSince = -1f;
        public float NextExplained;
        public string Order = "";
        public string Seen = "not looked at yet";

        /// <summary>PASS or FAIL of the last rescue, null when there was none since the last Forget.</summary>
        public string Result;

        public Companion(string name, VailActorTypeId type)
        {
            Name = name;
            Type = type;
        }

        public void Forget()
        {
            Steps.Clear();
            Result = null;
            Watch.Reset();
        }

        public void Reset()
        {
            Forget();
            Actor = null;
            Robby = null;
            FailedGoal = null;
            FailedAt = LookedAt = float.NegativeInfinity;
            DueSince = -1f;
            Seen = "not looked at yet";
        }
    }

    /// <summary>Only tests switch it on: every look and decision in the log.</summary>
    public static bool Explaining { get; set; }

    public string Name => "rescue";
    public float Rest => 0.1f;

    public string Doing { get; private set; } = "";

    public void Reset()
    {
        foreach (var companion in Companions)
            companion.Reset();
        _spots = null;
        _spotsOf = null;
        Explaining = false;
    }

    /// <summary>The first look at a character is slow: everything it needs is compiled before that.</summary>
    public bool Prepare()
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld)
            return false;
        if (BoltNetwork.isClient)
            return true;
        foreach (var type in new[] { typeof(Rescue), typeof(Landing), typeof(StuckWatch), typeof(WayOut), typeof(KelvinOrders), typeof(BadSpots) })
        {
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (!method.IsAbstract && !method.ContainsGenericParameters)
                    RuntimeHelpers.PrepareMethod(method.MethodHandle);
            }
        }

        foreach (var companion in Companions)
        {
            if (!Find(companion))
                continue;
            var position = companion.Actor.transform.position;
            _ = Describe(companion, position, Goal(companion, position), Time.realtimeSinceStartup);
            _ = UnderMap(companion.Actor, position + Vector3.down * (UnderGround * 2f));
        }

        return true;
    }

    public void Update(float now)
    {
        if (now < _nextLook || !Settings.Rescue.Value || BoltNetwork.isClient || !Session.Ready || !PlayerView.IsThere)
            return;
        _nextLook = now + LookEvery;
        if (Time.timeScale == 0f || VailWorldSimulation._instance == null || VailWorldSimulation._instance.IsPaused)
            return;
        // The world's data comes with loading, which may be later than the first look.
        if (_spotsOf != Worlds.Data)
        {
            _spotsOf = Worlds.Data;
            _spots = BadSpots.Parse(Worlds.Data.Parts.TryGetValue(SpotsName, out var text) ? text : null);
        }

        _turn = (_turn + 1) % Companions.Length;
        if (Companions[_turn].Type == VailActorTypeId.Robby && (Kidnapping.HasHim || KelvinRevive.Busy))
            return;
        LookAt(Companions[_turn], now);
    }

    private void LookAt(Companion who, float now)
    {
        Doing = $"look at {who.Name}";
        if (!Find(who))
        {
            who.Seen = "not near a player";
            return;
        }

        var actor = who.Actor;
        var position = actor.transform.position;
        var goal = Goal(who, position);
        var look = Describe(who, position, goal, now);
        who.LookedAt = now;
        var known = _spots.Known(position.x, position.y, position.z);
        var step = who.Watch.Next(now, look, known);
        if (who.Watch.Ended != null)
            Finish(who);
        if (Explaining && now >= who.NextExplained)
        {
            who.NextExplained = now + ExplainEvery;
            CoreLog.Info($"rescue: looks at {who.Name}: {who.Seen}; {who.Watch.Explain(now)}, step {step}{(who.DueSince >= 0f ? ", waits until nobody looks" : "")}");
        }

        if (step == RescueStep.None)
        {
            who.DueSince = -1f;
            return;
        }

        if (who.DueSince < 0f)
            who.DueSince = now;
        // Nobody should see it jump, if that can be avoided.
        if (step != RescueStep.Nudge && look.Trap != Trap.UnderMap && now - who.DueSince < WaitUnseen &&
            Endnight.Utilities.PlayerLocation.IsInPlayerView(position, SeenDistance, 0f))
            return;
        who.DueSince = -1f;
        Take(who, step, look.Trap, position, goal, now);
    }

    /// <summary>Only somebody near a player has a body. The others are moved as data by the game and cannot get stuck.</summary>
    private static bool Find(Companion who)
    {
        var actor = VailActorManager.FindActiveActor(who.Type);
        if (actor == null)
        {
            who.Actor = null;
            who.Robby = null;
            return false;
        }

        if (who.Actor == null || who.Actor.Pointer != actor.Pointer)
        {
            who.Actor = actor;
            who.Robby = who.Type == VailActorTypeId.Robby ? KelvinOrders.Of(actor) : null;
            if (who.Type == VailActorTypeId.Robby && who.Robby == null)
                CoreLog.Fail("rescue: Kelvin's orders were not found, they are ignored");
        }

        return actor.isActiveAndEnabled;
    }

    private static Transform FollowTarget(Companion who) => KelvinOrders.Follows(who.Robby);

    private static Vector3? Goal(Companion who, Vector3 position)
    {
        var actor = who.Actor;
        // On a long way to the followed player the walk may be a detour, so the player counts.
        var follow = FollowTarget(who);
        if (follow != null && Vector3.Distance(follow.position, position) > FollowDistance)
            return follow.position;
        if (actor._hasMoveToTarget && actor._moveToTarget != null)
            return actor._moveToTarget.position;
        return Time.realtimeSinceStartup - who.FailedAt < StuckWatch.NextStepAfter ? who.FailedGoal : null;
    }

    private static Look Describe(Companion who, Vector3 position, Vector3? goal, float now)
    {
        var actor = who.Actor;
        var state = actor.GetState()?._name ?? "";
        var trap = UnderMap(actor, position) ? Trap.UnderMap : state is "Swimming" or "Drowning" && actor.IsInSwimmableWater() ? Trap.Water : Trap.None;
        var hurt = actor.IsDead() || actor.IsDying() || state is "Injured" or "Dying" or "Dead" or "Captured";
        var asked = who.Robby != null && (who.Robby._waitingForOrders || who.Robby._injuredState != Robby.InjuredState.None);
        var busy = hurt || asked || Riding.Contains(state) || (trap != Trap.UnderMap && (!Free.Contains(state) || actor.IsSleeping()));

        var distance = goal.HasValue ? Vector3.Distance(goal.Value, position) : -1f;
        var walks = (actor._hasPath || actor._waitingForPath) && distance > ArrivedDistance;
        var follow = FollowTarget(who);
        var follows = follow != null && SameArea(follow, actor) && Vector3.Distance(follow.position, position) > FollowDistance;
        // Swimming on the spot next to a player who swims or sits in a boat is fine, alone or at a bank that he cannot climb it is not.
        var swims = trap == Trap.Water && NearestPlayer(actor, position) is { } player &&
                    (Vector3.Distance(player.position, position) > FollowDistance || (OrderOf(who) is "none" or "follow" && !Landing.OverDeepWater(player.position)));
        // Since the last look, whenever that was: with a fixed time some failed walks fell between two looks.
        var failed = float.IsFinite(who.FailedAt) && who.FailedAt >= who.LookedAt;
        var wants = walks || follows || swims || failed;

        who.Seen = FormattableString.Invariant($"{state}{(busy ? " (busy)" : "")}, {(wants ? "wants to walk" : "does not want to walk")}, goal {(distance < 0f ? "unknown" : $"{distance:0} m away")}, ") +
                   FormattableString.Invariant($"not moving for {who.Watch.StillFor:0} s, trap {trap}, at {position.x:0} {position.y:0} {position.z:0}{(who.Watch.Rescuing ? ", being rescued" : "")}");
        return new Look(position.x, position.y, position.z, busy, wants, trap, distance);
    }

    private static bool UnderMap(VailActor actor, Vector3 position)
    {
        if ((int)actor.AreaMask == 0)
        {
            if (Endnight.Environment.TerrainUtilities.GetTerrainHeight(position) - position.y < UnderGround)
                return false;
        }
        else if (Physics.Raycast(position + Vector3.up, Vector3.down, NoFloorWithin, ProjectSettings.StandableLayerMask(), QueryTriggerInteraction.Ignore))
        {
            // In a cave or bunker the height of the ground above says nothing: there it is a fall without a floor.
            return false;
        }

        // Under the ground, but on a floor where one can walk: a cave entrance or a cellar.
        AiUtilities.GetClosestNavMeshPoint(position, actor.GetNavGraphMask(), UnderGround, out var walkable, false);
        return !walkable;
    }

    private void Take(Companion who, RescueStep step, Trap trap, Vector3 position, Vector3? goal, float now)
    {
        Doing = $"{step} of {who.Name}";
        if (!who.Watch.Rescuing)
        {
            who.Steps.Clear();
            who.Result = null;
            who.Order = OrderOf(who);
            var times = _spots.Add(position.x, position.y, position.z);
            Worlds.Data.Parts[SpotsName] = _spots.ToString();
            CoreLog.Info(FormattableString.Invariant($"rescue: {who.Name} is stuck: {who.Watch.Reason}, at {position.x:0.0} {position.y:0.0} {position.z:0.0}, time {times} here, order {who.Order}"));
        }

        var player = NearestPlayer(who.Actor, position);
        Vector3? place = null;
        if (step == RescueStep.Nudge)
        {
            // A new way from the same place is the same way: whoever stands beside the walkable ground is put back onto it.
            place = Landing.Beside(who.Actor, position);
            if (place.HasValue && Vector3.Distance(place.Value, position) < OffGround)
                place = null;
        }
        else if (step == RescueStep.Hop)
        {
            place = Landing.Hop(who.Actor, position, goal, player?.position, trap == Trap.Water, _spots);
            if (!place.HasValue)
            {
                Note(who, "hop found no place");
                step = RescueStep.Teleport; // Waiting would not help.
            }
        }

        if (step == RescueStep.Teleport)
        {
            place = Teleport(who, position, goal, player);
            if (!place.HasValue)
            {
                Note(who, "teleport found no place");
                who.Watch.NoPlace(now);
                return;
            }
        }

        Interrupt(who.Actor);
        var name = step.ToString().ToLowerInvariant();
        if (place.HasValue)
        {
            Landing.Put(who.Actor, place.Value, goal);
            name += FormattableString.Invariant($" {Vector3.Distance(place.Value, position):0.0} m to {place.Value.x:0.0} {place.Value.y:0.0} {place.Value.z:0.0}");
        }

        Note(who, name);
        var at = who.Actor.transform.position;
        who.Watch.Took(step, now, at.x, at.y, at.z);
    }

    private static void Note(Companion who, string text)
    {
        // The search for a place can go on for as long as the player swims.
        if (who.Steps.LastOrDefault() == text)
            return;
        who.Steps.Add(text);
        CoreLog.Info($"rescue: {who.Name}: {text}");
    }

    private Vector3? Teleport(Companion who, Vector3 position, Vector3? goal, Transform player)
    {
        var actor = who.Actor;
        // The second time the goal itself is probably the trouble.
        var again = who.Steps.Any(s => s.StartsWith("teleport") && !s.EndsWith("no place"));
        var follow = FollowTarget(who);
        if (follow != null && SameArea(follow, actor) && Landing.NearPlayer(actor, follow, _spots) is { } nearFollowed)
            return nearFollowed;
        if (follow == null && goal.HasValue && !again && !Landing.IsClosed(actor, goal.Value, player?.position) && Vector3.Distance(goal.Value, position) > ArrivedDistance &&
            Landing.NearGoal(actor, goal.Value, _spots) is { } nearGoal)
            return nearGoal;
        // Virginia does not walk up to strangers, so she is not put next to them either.
        if (player != null && follow == null && (who.Robby != null || actor.GetWorldSimActor()?.GetPlayerSentimentLevel() > 0) &&
            Landing.NearPlayer(actor, player, _spots) is { } nearPlayer)
            return nearPlayer;
        // The player swims or sits in a boat: at least out of here, and from there he comes by himself.
        return Landing.Around(actor, position, _spots);
    }

    private static void Finish(Companion who)
    {
        var order = OrderOf(who);
        var text = $"{who.Name}: {who.Watch.Ended}; steps: {string.Join(", ", who.Steps)}; order {(order == who.Order ? $"kept ({order})" : $"was {who.Order}, is {order}")}";
        who.Result = $"{(who.Watch.Worked ? "PASS" : "FAIL")} {text}";
        // Not a fault of the mod that needs a FAIL in a player's log.
        CoreLog.Info($"rescue: {(who.Watch.Worked ? "worked" : "did not work")}, {text}");
    }

    /// <summary>Orders are separate from the walk, so a rescue keeps them. This is to prove it.</summary>
    private static string OrderOf(Companion who)
    {
        if (who.Robby == null)
            return "none";
        if (FollowTarget(who) != null)
            return "follow";
        var order = who.Robby._activeOrder?.OrderData;
        return order == null ? "none" : string.IsNullOrEmpty(order._itemName) ? "unnamed" : order._itemName;
    }

    private static void Interrupt(VailActor actor)
    {
        _ownInterrupt = true;
        try
        {
            if (actor._waitingForPath)
                actor.CancelFindPath();
            Orders.Told(actor, "rescue", "nudge");
            actor.InterruptCurrentAction(InterruptReason.MovementStuck);
        }
        finally
        {
            _ownInterrupt = false;
        }
    }

    private static bool SameArea(Transform player, VailActor actor)
    {
        foreach (var location in Endnight.Utilities.PlayerLocation._players)
        {
            // Not always the same object as the one that is followed, but always at the same place.
            if (location != null && Vector3.Distance(location.transform.position, player.position) < SamePlayer)
                return location.AreaMask == (int)actor.AreaMask;
        }

        return false;
    }

    /// <summary>The nearest player in the same part of the world (outside, or the same cave).</summary>
    private static Transform NearestPlayer(VailActor actor, Vector3 position)
    {
        Transform nearest = null;
        var best = float.MaxValue;
        foreach (var location in Endnight.Utilities.PlayerLocation._players)
        {
            if (location == null || !location.IsActive || location.AreaMask != (int)actor.AreaMask)
                continue;
            var distance = Vector3.Distance(location.transform.position, position);
            if (distance >= best)
                continue;
            best = distance;
            nearest = location.transform;
        }

        return nearest;
    }

    /// <summary>The game ends a walk when it finds no path or makes no progress. Until the next try the character looks idle, so this is remembered.</summary>
    [HarmonyPatch(typeof(VailActor), nameof(VailActor.InterruptCurrentAction))]
    internal static class InterruptPatch
    {
        private static void Prefix(VailActor __instance, InterruptReason reason)
        {
            if (reason is < InterruptReason.FindPathTimeout or > InterruptReason.NoProgress || _ownInterrupt || BoltNetwork.isClient)
                return;
            try
            {
                foreach (var who in Companions)
                {
                    if (who.Actor == null || who.Actor.Pointer != __instance.Pointer)
                        continue;
                    who.FailedAt = Time.realtimeSinceStartup;
                    // Never the goal of an earlier walk: he could be put there.
                    who.FailedGoal = __instance._hasMoveToTarget && __instance._moveToTarget != null ? __instance._moveToTarget.position : null;
                }
            }
            catch (Exception e)
            {
                CoreLog.Fail($"rescue, failed walk: {e.Message}");
            }
        }
    }
}
