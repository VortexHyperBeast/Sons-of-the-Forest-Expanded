using Sons.Ai;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using Sons.Animation.Mae;
using Sons.Gameplay;
using Sons.Physics;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Puts Kelvin or Virginia into places they cannot leave, and checks from outside whether Expanded Core got them out.</summary>
internal static class Stuck
{
    private const float RescueTime = 120f;
    private const float LookEvery = 5f;
    private const float DeepUnder = 15f;
    private const float SwimDepth = 2.5f;

    /// <summary>The core's small step goes at least 4 m, its longest 15 m.</summary>
    private const float SmallPlace = 2f;
    private const float LargePlace = 18f;

    private const float RunSpeed = 2f;

    /// <summary>The nudge moves somebody only as far as the walkable ground.</summary>
    private const float EdgePlace = 0.25f;

    private static string _how;
    private static int _waysBefore;

    /// <summary>Kelvin gets up if he is still hurt from the crash, and follows. Virginia is made a friend.</summary>
    public static IEnumerable<Step> Follow(VailActorTypeId type, bool partner)
    {
        foreach (var step in World.Companion(type))
            yield return step;
        var actor = Body(type);
        if (type == VailActorTypeId.Virginia)
        {
            var me = LocalPlayer.GameObject.GetComponentInChildren<PlayerStimuli>(true) ?? throw new CommandFailed("the player has no PlayerStimuli");
            VailWorldSimulation.Instance().AddVirginiaSentiment(me, 100f);
            yield return Step.Until("Virginia to like the player", 5f, () => World.FindCompanion(type)?.GetPlayerSentimentLevel() > 0);
            ConsoleLog.Info($"Virginia likes the player, level {World.FindCompanion(type).GetPlayerSentimentLevel()}. She walks where she wants");
            yield break;
        }

        var kelvin = ExpandedCore.KelvinOrders.Of(actor);
        if (kelvin == null)
            throw new CommandFailed($"Kelvin's orders were not found, he is made of: {string.Join(", ", actor.GetComponents<Component>().Select(c => c.GetIl2CppType().Name))}");
        if (kelvin._injuredState != Robby.InjuredState.None)
        {
            // What the game does at the end of helping him up, without the scene in between.
            kelvin.SetInjuredState(Robby.InjuredState.None);
            kelvin.EnableActorCollisionAndLook(true);
            yield return Step.WaitUpTo(3f, () => actor.GetState()._name != "Injured");
            if (actor.GetState()._name == "Injured")
                actor.SetCurrentState(State.World);
            yield return Step.Until("Kelvin to get up", 5f, () => actor.GetState()._name != "Injured");
            ConsoleLog.Info("Kelvin got up");
        }

        kelvin.ServerGiveOrders(Robby.OrderType.Follow, 0, 0, partner ? World.Partner() : LocalPlayer.Transform);
        yield return Step.Until("Kelvin to follow", 5f, () => ExpandedCore.KelvinOrders.Follows(kelvin) != null);
        ConsoleLog.Info($"Kelvin follows {(partner ? "the partner" : "this player")}, state {actor.GetState()._name}");
    }

    /// <summary>
    /// path = a new path is enough; edge = a step beside the walkable ground; closed = a rock or hollow of this map that nobody can walk out of, not held at all; spot = must be put a few metres away; area = only far away it can walk again; map and water = put there and held.
    /// The player is moved away, so that there is somewhere to go.
    /// </summary>
    public static IEnumerable<Step> Put(VailActorTypeId type, string how)
    {
        if (how is not ("path" or "edge" or "closed" or "spot" or "area" or "map" or "water"))
            throw new CommandFailed("stuck kelvin path, edge, closed, spot, area, map or water, or stuck off");
        World.RequireHost();
        Off();
        foreach (var step in World.Companion(type))
            yield return step;
        yield return Step.Wait(1f);
        var actor = Body(type);
        CoreCommands.Run($"rescue forget {NameOf(type)}");
        CoreCommands.Run("rescue watch on");
        var place = how switch
        {
            "map" => Endnight.Environment.TerrainUtilities.GetTerrainPosition(actor.transform.position) + Vector3.down * DeepUnder,
            "water" => FindWater(actor.transform.position),
            "edge" => FindEdge(actor),
            "closed" => FindClosed(actor),
            _ => actor.transform.position,
        };
        if (!AiUtilities.RandomPointOnNavMeshRing(Flat(place, LocalPlayer.Transform.position.y), new Vector2(38f, 45f), out var away, true))
            throw new CommandFailed("found no place 40 m away for the player, start somewhere else");
        _how = how;
        if (how is "map" or "water" or "edge" or "closed")
            actor.SetPositionAndRotation(place, actor.transform.rotation, true);
        if (Vector3.Distance(actor.transform.position, place) > 1f)
            throw new CommandFailed($"{type} could not be put to {World.Format(place)}");
        _waysBefore = -1;
        // The game helps under the map and in water too. Here only the core counts, so its help is taken back.
        if (how is "map" or "water")
            Hold.Start(actor, SmallPlace, byCore: () => CoreCommands.Ask($"rescue quiet {NameOf(type)}") is var said && (said.Contains("hop ") || said.Contains("teleport ")));
        else if (how == "edge")
            Hold.Start(actor, EdgePlace, EdgePlace);
        else if (how != "closed")
            Hold.Start(actor, how == "area" ? LargePlace : SmallPlace);
        foreach (var step in World.GoTo(away + Vector3.up))
            yield return step;
        SendAway(type);
        ConsoleLog.Info($"{type} is held ({how}) at {World.Format(place)}, the player {Vector3.Distance(place, LocalPlayer.Transform.position):0} m away. Next: rescued {NameOf(type)}");
    }

    /// <summary>Waits for the core's own verdict and does not trust it: the character must really have been put out, by the core and not by the game.</summary>
    /// <param name="by">The last step that was needed: nudge, hop or teleport. Null: any.</param>
    public static IEnumerable<Step> Rescued(VailActorTypeId type, string by)
    {
        World.RequireHost();
        if (_how == null)
            throw new CommandFailed("first: stuck kelvin spot");
        var line = $"rescue {NameOf(type)}";
        var answer = "";
        var byGame = false;
        for (var end = Time.realtimeSinceStartup + RescueTime; Time.realtimeSinceStartup < end;)
        {
            yield return Step.WaitUpTo(LookEvery, () =>
            {
                answer = CoreCommands.Ask(line);
                if (Hold.Active && _how == "path" && answer.Contains("steps: nudge"))
                {
                    // Free only once the game really has a new way because of it, as if that led around the obstacle.
                    if (_waysBefore < 0)
                        _waysBefore = Hold.Ways;
                    else if (Hold.Ways > _waysBefore && VailActorManager.FindActiveActor(type) is { _hasPath: true, _waitingForPath: false })
                        Hold.End();
                }

                byGame = answer.Contains("no rescue") && (_how == "closed" ? OnPlayersGround(type) : !Hold.Active);
                return byGame || Over(answer);
            });
            if (byGame || Over(answer))
                break;
            // So that a FAIL can be understood without another test.
            ConsoleLog.Info($"{CoreCommands.Ask($"rescue look {NameOf(type)}")}; {InGame(type)}; {Hold.Describe()}");
            SendAway(type);
        }

        var held = Hold.Active;
        var how = _how;
        var text = how switch
        {
            "path" => $"the game had looked for {Math.Max(_waysBefore, 0)} ways by itself before the nudge; {Hold.Describe()}",
            "closed" => "nothing held it, only the ground",
            _ => Hold.Describe(),
        };
        Off();
        if (byGame)
            throw new CommandFailed($"{type} got out before any rescue, so this proves nothing: {text}");
        if (!answer.StartsWith("PASS "))
            throw new CommandFailed($"{answer}; {text}");
        if (held)
            throw new CommandFailed($"the core says it worked, but {type} was still held: {answer}; {text}");
        if (how == "closed" && !OnPlayersGround(type))
            throw new CommandFailed($"the core says it worked, but {type} is still on ground without a way to the player: {answer}");
        if (by != null && !answer.Contains($"last step: {by}"))
            throw new CommandFailed($"expected {by} as the last step: {answer}; {text}");
        ConsoleLog.Info($"{answer[5..]}; {text}; now {Vector3.Distance(LocalPlayer.Transform.position, Body(type).transform.position):0} m from the player");
    }

    public static void Off()
    {
        Hold.End();
        _how = null;
        if (CoreCommands.Ask("rescue watch off") is var answer && answer.StartsWith("FAIL "))
            ConsoleLog.Info(answer);
    }

    private static bool Over(string answer) => answer.StartsWith("PASS ") || answer.Contains("still stuck after");

    /// <summary>The game's own view of the walk.</summary>
    private static string InGame(VailActorTypeId type)
    {
        var actor = VailActorManager.FindActiveActor(type);
        return actor == null
            ? "no body"
            : FormattableString.Invariant($"game: path {actor._hasPath}, looks for one {actor._waitingForPath}, target {actor._hasMoveToTarget}, stuck for {actor._timeMovementStuck:0.0} s, no progress for {actor._timeWithoutWaypointProgress:0.0} s");
    }

    /// <summary>Virginia follows nobody. When she is content where she is, she is told to walk to the player.</summary>
    private static void SendAway(VailActorTypeId type)
    {
        var actor = VailActorManager.FindActiveActor(type);
        if (actor == null || type != VailActorTypeId.Virginia || actor._hasPath || actor._waitingForPath)
            return;
        actor.InterruptCurrentAction(InterruptReason.Unknown);
        actor.SetupMoveToWorld(new MoveToParams { Speeds = SpeedRangeSet.Convert(RunSpeed), StopMinDistance = 1f, StopMaxDistance = 1f, MaxPathEndDistance = 5f }, LocalPlayer.Transform.position);
        ConsoleLog.Info("told Virginia to walk to the player");
    }

    /// <summary>For host and guest: both must see the character at the same place.</summary>
    public static string Where(VailActorTypeId type)
    {
        World.RequireWorld();
        var position = Body(type).transform.position;
        return $"{type} is at {World.Format(position)}, {Vector3.Distance(position, LocalPlayer.Transform.position):0} m away";
    }

    private static string NameOf(VailActorTypeId type) => type == VailActorTypeId.Robby ? "kelvin" : "virginia";

    private static VailActor Body(VailActorTypeId type)
    {
        var actor = VailActorManager.FindActiveActor(type);
        return actor != null ? actor : throw new CommandFailed($"{type} has no body near the player");
    }

    /// <summary>All ground that one can walk between has the same number.</summary>
    private static uint? AreaAt(Vector3 place) => AiUtilities.GetNearestNode(place, (Pathfinding.GraphMask)AiUtilities.TerrainNavGraphMask, false)?.node?.Area;

    private static bool OnPlayersGround(VailActorTypeId type) =>
        AreaAt(Body(type).transform.position) == AreaAt(LocalPlayer.Transform.position);

    /// <summary>A place on the ground, a step away from where one can walk, as beside a rock or a trunk.</summary>
    private static Vector3 FindEdge(VailActor actor)
    {
        foreach (var ground in Around(actor.transform.position, 3f, 60f, 3f))
        {
            var node = AiUtilities.GetNearestNode(ground, actor.GetNavGraphMask(), false);
            if (node?.node == null || Mathf.Abs(node.position.y - ground.y) > 1f || WaterUtilities.WorldPositionDepthInWater(ground, false) > 0.2f)
                continue;
            if (Vector3.Distance(Flat(node.position, 0f), Flat(ground, 0f)) is > 0.7f and < 1.6f)
                return ground;
        }

        throw new CommandFailed("no edge of the walkable ground within 60 m");
    }

    /// <summary>Walkable ground of this map without a way to where the player is.</summary>
    private static Vector3 FindClosed(VailActor actor)
    {
        var open = AreaAt(LocalPlayer.Transform.position);
        foreach (var ground in Around(actor.transform.position, 10f, 300f, 5f))
        {
            var node = AiUtilities.GetNearestNode(ground + Vector3.up * 3f, actor.GetNavGraphMask(), false);
            if (node?.node == null || !node.node.Walkable || node.node.Area == open || Vector3.Distance(node.position, ground) > 8f || node.position.y < ground.y - 1f)
                continue;
            if (WaterUtilities.WorldPositionDepthInWater(node.position, false) < 0.2f)
            {
                ConsoleLog.Info($"closed ground number {node.node.Area}, the player's is {open}");
                return node.position;
            }
        }

        throw new CommandFailed("no closed ground within 300 m, start somewhere else");
    }

    private static IEnumerable<Vector3> Around(Vector3 from, float first, float last, float step)
    {
        for (var ring = first; ring <= last; ring += step)
        {
            for (var angle = 0; angle < 360; angle += 15)
                yield return Endnight.Environment.TerrainUtilities.GetTerrainPosition(from + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * ring);
        }
    }

    public static Vector3 FindWater(Vector3 from)
    {
        for (var ring = 20f; ring <= 400f; ring += 20f)
        {
            for (var angle = 0; angle < 360; angle += 15)
            {
                var ground = Endnight.Environment.TerrainUtilities.GetTerrainPosition(from + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * ring);
                var depth = WaterUtilities.WorldPositionDepthInWater(ground, false);
                if (depth > SwimDepth)
                    return ground + Vector3.up * (depth - 1.5f);
            }
        }

        throw new CommandFailed("no deep water within 400 m");
    }

    private static Vector3 Flat(Vector3 v, float height) => new(v.x, height, v.z);
}
