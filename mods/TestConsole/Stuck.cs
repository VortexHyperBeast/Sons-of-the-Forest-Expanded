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
    private const float RescueTime = 200f;
    private const float LookEvery = 5f;
    private const float DeepUnder = 15f;
    private const float SwimDepth = 2.5f;

    /// <summary>The core's small step goes at least 4 m, its longest 15 m.</summary>
    private const float SmallPlace = 2f;
    private const float LargePlace = 18f;

    private const float RunSpeed = 2f;

    private static string _how;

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
        yield return Step.Until("Kelvin to follow", 5f, () => kelvin.Sons_Ai_Vail_IRobbyCallbacks_GetFollowTarget() != null);
        ConsoleLog.Info($"Kelvin follows {(partner ? "the partner" : "this player")}, state {actor.GetState()._name}");
    }

    /// <summary>
    /// path = a new path is enough; spot = must be put a few metres away; area = only far away it can walk again; map and water = put there and held.
    /// The player is moved away, so that there is somewhere to go.
    /// </summary>
    public static IEnumerable<Step> Put(VailActorTypeId type, string how)
    {
        if (how is not ("path" or "spot" or "area" or "map" or "water"))
            throw new CommandFailed("stuck kelvin path, spot, area, map or water, or stuck off");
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
            _ => actor.transform.position,
        };
        if (!AiUtilities.RandomPointOnNavMeshRing(Flat(place, LocalPlayer.Transform.position.y), new Vector2(38f, 45f), out var away, true))
            throw new CommandFailed("found no place 40 m away for the player, start somewhere else");
        _how = how;
        if (how is "map" or "water")
            actor.SetPositionAndRotation(place, actor.transform.rotation, true);
        if (Vector3.Distance(actor.transform.position, place) > 1f)
            throw new CommandFailed($"{type} could not be put to {World.Format(place)}");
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
                    Hold.End(); // As if the new path led around the obstacle.
                byGame = !Hold.Active && answer.Contains("no rescue");
                return byGame || Over(answer);
            });
            if (byGame || Over(answer))
                break;
            // So that a FAIL can be understood without another test.
            ConsoleLog.Info($"{CoreCommands.Ask($"rescue look {NameOf(type)}")}; {InGame(type)}; {Hold.Describe()}");
            SendAway(type);
        }

        var held = Hold.Active;
        var text = Hold.Describe();
        Off();
        if (byGame)
            throw new CommandFailed($"{type} got out before any rescue, so this proves nothing: {text}");
        if (!answer.StartsWith("PASS "))
            throw new CommandFailed($"{answer}; {text}");
        if (held)
            throw new CommandFailed($"the core says it worked, but {type} was still held: {answer}; {text}");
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

    private static Vector3 FindWater(Vector3 from)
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
