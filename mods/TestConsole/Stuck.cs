using Sons.Ai;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using Sons.Gameplay;
using Sons.Physics;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Puts Kelvin or Virginia into places they cannot leave, and checks from outside whether Expanded Core got them out.</summary>
internal static class Stuck
{
    private const float PenInside = 3f;
    private const float PenHeight = 5f;
    private const float WallThickness = 0.5f;
    private const float RescueTime = 200f;
    private const float LookEvery = 15f;
    private const float DeepUnder = 15f;
    private const float SwimDepth = 2.5f;

    private static readonly List<GameObject> Pen = new();
    private static Vector3 _place;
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

    /// <summary>The player is moved away, so that there is somewhere to go.</summary>
    public static IEnumerable<Step> Put(VailActorTypeId type, string how)
    {
        if (how is not ("pen" or "map" or "water"))
            throw new CommandFailed("stuck kelvin pen, stuck kelvin map, stuck kelvin water or stuck off");
        World.RequireHost();
        RemovePen();
        foreach (var step in World.Companion(type))
            yield return step;
        yield return Step.Wait(1f);
        var actor = Body(type);
        CoreCommands.Run($"rescue forget {NameOf(type)}");
        _how = how;
        switch (how)
        {
            case "pen":
                _place = actor.transform.position;
                BuildPen(_place, actor);
                break;
            case "map":
                _place = Endnight.Environment.TerrainUtilities.GetTerrainPosition(actor.transform.position) + Vector3.down * DeepUnder;
                break;
            default:
                _place = FindWater(actor.transform.position);
                break;
        }

        if (how != "pen")
            actor.SetPositionAndRotation(_place, actor.transform.rotation, true);
        yield return Step.Wait(1f);

        if (!AiUtilities.RandomPointOnNavMeshRing(Flat(_place, LocalPlayer.Transform.position.y), new Vector2(35f, 45f), out var away, true))
            throw new CommandFailed("found no place 40 m away for the player, start somewhere else");
        foreach (var step in World.GoTo(away + Vector3.up))
            yield return step;
        ConsoleLog.Info($"{type} is in the {how} at {World.Format(_place)}, the player {Vector3.Distance(_place, LocalPlayer.Transform.position):0} m away. Next: rescued {NameOf(type)}");
    }

    /// <summary>Waits for the core's own verdict and does not trust it: the character must really be out.</summary>
    public static IEnumerable<Step> Rescued(VailActorTypeId type)
    {
        World.RequireHost();
        if (_how == null)
            throw new CommandFailed("first: stuck kelvin pen");
        var line = $"rescue {NameOf(type)}";
        var leftBy = "";
        var over = false;
        for (var end = Time.realtimeSinceStartup + RescueTime; !over && leftBy != "the game" && Time.realtimeSinceStartup < end;)
        {
            yield return Step.WaitUpTo(LookEvery, () =>
            {
                var answer = CoreCommands.Ask(line);
                if (leftBy == "" && IsOut(type))
                    leftBy = answer.Contains("no rescue") ? "the game" : "the rescue";
                return over = answer.StartsWith("PASS");
            });
            if (over || leftBy == "the game")
                break;
            // So that a FAIL can be understood without another test.
            ConsoleLog.Info(CoreCommands.Ask($"rescue look {NameOf(type)}"));
            if (CoreCommands.Ask(line).Contains("no rescue"))
                SendAway(type);
        }

        if (leftBy == "the game")
            throw new CommandFailed($"{type} left the {_how} before any rescue, so this proves nothing: do it again");
        CoreCommands.Run(line);
        if (!IsOut(type))
            throw new CommandFailed($"the core says it worked, but {type} is still in the {_how}, at {World.Format(Body(type).transform.position)}");
        ConsoleLog.Info($"{type} is out of the {_how}, now {Vector3.Distance(_place, Body(type).transform.position):0} m from it and {Vector3.Distance(LocalPlayer.Transform.position, Body(type).transform.position):0} m from the player");
        RemovePen();
    }

    /// <summary>Virginia may be content where she is. Then she is told to walk to the player, in the way she walked last.</summary>
    private static void SendAway(VailActorTypeId type)
    {
        var actor = VailActorManager.FindActiveActor(type);
        if (actor == null || type != VailActorTypeId.Virginia || actor._hasPath || actor._waitingForPath)
            return;
        if (actor._moveToParams == null)
        {
            ConsoleLog.Info("Virginia does not want to go anywhere, and she has not walked yet");
            return;
        }

        actor.SetupMoveToWorld(actor._moveToParams, LocalPlayer.Transform.position);
        ConsoleLog.Info("Virginia did not want to go anywhere, told her to walk to the player");
    }

    /// <summary>For host and guest: both must see the character at the same place.</summary>
    public static string Where(VailActorTypeId type)
    {
        World.RequireWorld();
        var position = Body(type).transform.position;
        return $"{type} is at {World.Format(position)}, {Vector3.Distance(position, LocalPlayer.Transform.position):0} m away";
    }

    public static void RemovePen()
    {
        foreach (var wall in Pen)
        {
            if (wall != null)
                UnityEngine.Object.Destroy(wall);
        }

        Pen.Clear();
    }

    private static string NameOf(VailActorTypeId type) => type == VailActorTypeId.Robby ? "kelvin" : "virginia";

    private static VailActor Body(VailActorTypeId type)
    {
        var actor = VailActorManager.FindActiveActor(type);
        return actor != null ? actor : throw new CommandFailed($"{type} has no body near the player");
    }

    private static bool IsOut(VailActorTypeId type)
    {
        var actor = VailActorManager.FindActiveActor(type);
        if (actor == null)
            return false;
        var position = actor.transform.position;
        return _how switch
        {
            "pen" => Vector3.Distance(Flat(position, 0f), Flat(_place, 0f)) > PenInside * 0.5f * 1.5f + WallThickness,
            "map" => Endnight.Environment.TerrainUtilities.GetTerrainHeight(position) - position.y < 1f,
            _ => WaterUtilities.WorldPositionDepthInWater(position, false) < 1f,
        };
    }

    /// <summary>Four walls that the game's paths know nothing about, as with a wrongly placed object.</summary>
    private static void BuildPen(Vector3 middle, VailActor actor)
    {
        var layer = SolidLayer(actor);
        const float out_ = (PenInside + WallThickness) / 2f;
        foreach (var side in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "ExpandedTestPen";
            wall.layer = layer;
            wall.transform.position = middle + side * out_ + Vector3.up * (PenHeight / 2f - 1f);
            wall.transform.rotation = Quaternion.LookRotation(side);
            wall.transform.localScale = new Vector3(PenInside + WallThickness * 2f, PenHeight, WallThickness);
            Pen.Add(wall);
        }

        ConsoleLog.Info($"pen on layer {layer} {LayerMask.LayerToName(layer)}");
    }

    /// <summary>A layer that stops the character itself, if possible one that also counts as ground for the game.</summary>
    private static int SolidLayer(VailActor actor)
    {
        var ground = (int)ProjectSettings.StandableLayerMask();
        var mover = actor._useActorMover && actor._actorMover != null ? actor._actorMover._layerMask : 0;
        var body = actor._characterController != null ? actor._characterController.gameObject.layer : actor.gameObject.layer;
        var stops = Enumerable.Range(0, 32).Where(l => (mover & (1 << l)) != 0 || !UnityEngine.Physics.GetIgnoreLayerCollision(l, body)).ToList();
        string Names(IEnumerable<int> layers) => string.Join(", ", layers.Select(l => $"{l} {LayerMask.LayerToName(l)}"));
        ConsoleLog.Info($"layers: body {Names(new[] { body })}; stop it: {Names(stops)}; ground: {Names(Enumerable.Range(0, 32).Where(l => (ground & (1 << l)) != 0))}");
        if (stops.Count == 0)
            throw new CommandFailed("nothing stops this character");
        return stops.Where(l => LayerMask.LayerToName(l) != "Terrain").OrderByDescending(l => (ground & (1 << l)) != 0).DefaultIfEmpty(stops[0]).First();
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
