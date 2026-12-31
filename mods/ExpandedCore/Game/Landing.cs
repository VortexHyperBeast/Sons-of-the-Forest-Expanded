using Endnight.Utilities;
using Pathfinding;
using Sons.Ai;
using Sons.Ai.Vail;
using Sons.Physics;
using UnityEngine;

namespace ExpandedCore;

/// <summary>Finds ground where a character can stand and from where it can walk on, and puts it there.</summary>
internal static class Landing
{
    private const float BodyRadius = 0.45f;
    private const float BodyMiddle = 1.1f;
    private const float DeepWater = 1f;
    private const float MostHop = 15f;
    private const float ShoreReach = 8f;
    private const float BesideReach = 2f;
    private const float FarAway = 60f;
    private const int Directions = 8;

    private static readonly float[] HopRings = { 0f, 4f, 7f, 10f };
    private static readonly float[] ShoreRings = { 0f, 4f, 8f, 12f, 17f, 23f, 30f, 40f };
    private static readonly float[] PlayerRings = { 12f, 16f, 9f };
    private static readonly float[] GoalRings = { 2f, 5f, 9f };
    private static readonly float[] JustThere = { 0f };
    private static readonly float[] WideRings = { 20f, 35f };

    private static int _solidFor = -1;
    private static int _solid;

    /// <summary>The nearest clear ground that is connected with the goal, so that it does not end up in the same closed place.</summary>
    public static Vector3? Hop(VailActor actor, Vector3 from, Vector3? goal, Vector3? player, bool inWater, BadSpots spots)
    {
        // Under the map the height says nothing.
        var ground = (int)actor.AreaMask == 0 ? Mathf.Max(from.y, Endnight.Environment.TerrainUtilities.GetTerrainHeight(from)) : from.y;
        var middle = new Vector3(from.x, ground, from.z);
        // Under the ground the nearest walkable one may be that of a cave, so it is asked for up here.
        var area = WayOut.Ground(AreaOf(actor, middle), AreaOf(actor, goal), AreaOf(actor, player));
        foreach (var ring in Rings(middle, inWater ? ShoreRings : HopRings, (goal ?? from) - from))
        {
            var point = ring;
            if (inWater && (int)actor.AreaMask == 0)
            {
                // The nearest ground below a swimmer is the bottom of the lake: only places on the shore are asked for.
                point = Endnight.Environment.TerrainUtilities.GetTerrainPosition(ring);
                if (WaterUtilities.WorldPositionDepthInWater(point, false) > DeepWater)
                    continue;
            }

            var place = Stand(actor, point, area, inWater ? ShoreReach : MostHop);
            // Less than two metres away it would be stuck at the same thing again.
            if (place.HasValue && Vector3.Distance(place.Value, from) > 2f && !Blocked(from, place.Value, spots))
                return place;
        }

        return null;
    }

    /// <summary>The walkable ground right next to somebody. Null when there is none.</summary>
    public static Vector3? Beside(VailActor actor, Vector3 from) => Stand(actor, from, null, BesideReach);

    /// <summary>Nobody can walk from this goal to the players.</summary>
    public static bool IsClosed(VailActor actor, Vector3 goal, Vector3? player) => WayOut.Closed(AreaOf(actor, goal), AreaOf(actor, player));

    /// <summary>A player there swims, or sits in something that does.</summary>
    public static bool OverDeepWater(Vector3 place) =>
        WaterUtilities.WorldPositionDepthInWater(Endnight.Environment.TerrainUtilities.GetTerrainPosition(place), false) > DeepWater;

    /// <summary>Some metres away from a player, behind them if possible.</summary>
    public static Vector3? NearPlayer(VailActor actor, Transform player, BadSpots spots)
    {
        var middle = player.position;
        var area = AreaOf(actor, middle);
        Vector3? visible = null;
        foreach (var point in Rings(middle, PlayerRings, -player.forward))
        {
            var place = Stand(actor, point, area, 8f);
            if (!place.HasValue || spots.Near(place.Value.x, place.Value.y, place.Value.z))
                continue;
            if (!PlayerLocation.IsInPlayerView(place.Value, FarAway, 3f))
                return place;
            visible ??= place;
        }

        return visible;
    }

    public static Vector3? NearGoal(VailActor actor, Vector3 goal, BadSpots spots) => First(actor, goal, GoalRings, AreaOf(actor, goal), spots);

    /// <summary>For somebody who is nobody's friend: further away from the bad place, on the largest connected ground around.</summary>
    public static Vector3? Around(VailActor actor, Vector3 from, BadSpots spots)
    {
        foreach (var point in Rings(from, WideRings, Vector3.forward))
        {
            if (First(actor, point, JustThere, null, spots) is { } place)
                return place;
        }

        return null;
    }

    public static void Put(VailActor actor, Vector3 place, Vector3? goal)
    {
        var ahead = (goal ?? place) - place;
        ahead.y = 0f;
        var rotation = ahead.sqrMagnitude > 1f ? Quaternion.LookRotation(ahead) : actor.transform.rotation;
        Orders.Told(actor, "rescue", $"put to {place.x:0} {place.y:0} {place.z:0}");
        actor.SetPositionAndRotation(place, rotation, true);
        actor._moveState?.ClearFalling();
    }

    private static Vector3? First(VailActor actor, Vector3 middle, float[] rings, uint? area, BadSpots spots)
    {
        foreach (var point in Rings(middle, rings, Vector3.forward))
        {
            var place = Stand(actor, point, area, 8f);
            if (place.HasValue && !spots.Near(place.Value.x, place.Value.y, place.Value.z))
                return place;
        }

        return null;
    }

    private static bool Blocked(Vector3 from, Vector3 place, BadSpots spots) =>
        // The spot it is stuck at was just noted and reaches four metres.
        Vector3.Distance(from, place) > 4f && spots.Near(place.x, place.y, place.z);

    private static IEnumerable<Vector3> Rings(Vector3 middle, float[] rings, Vector3 first)
    {
        first.y = 0f;
        first = first.sqrMagnitude < 0.01f ? Vector3.forward : first.normalized;
        foreach (var ring in rings)
        {
            for (var i = 0; i < (ring == 0f ? 1 : Directions); i++)
            {
                // First direction, then to both sides of it.
                var angle = (i + 1) / 2 * (360f / Directions) * (i % 2 == 0 ? 1f : -1f);
                yield return middle + Quaternion.Euler(0f, angle, 0f) * first * ring;
            }
        }
    }

    /// <summary>All ground that one can walk to from this point has the same number. Null when unknown.</summary>
    private static uint? AreaOf(VailActor actor, Vector3? point)
    {
        if (point == null)
            return null;
        var node = AiUtilities.GetNearestNode(point.Value, actor.GetNavGraphMask(), false)?.node;
        return node == null ? null : node.Area;
    }

    /// <summary>Everything the body collides with. The ground alone leaves out some walls and trees.</summary>
    private static int Solid(VailActor actor)
    {
        var body = actor._characterController != null ? actor._characterController.gameObject.layer : actor.gameObject.layer;
        if (_solidFor == body)
            return _solid;
        _solid = actor._actorMover != null ? actor._actorMover._layerMask : 0;
        for (var layer = 0; layer < 32; layer++)
        {
            if (!UnityEngine.Physics.GetIgnoreLayerCollision(layer, body))
                _solid |= 1 << layer;
        }

        _solidFor = body;
        return _solid;
    }

    private static Vector3? Stand(VailActor actor, Vector3 point, uint? area, float reach)
    {
        var rule = new NNConstraint { graphMask = actor.GetNavGraphMask(), constrainWalkability = true, walkable = true, constrainDistance = true };
        if (area.HasValue)
        {
            rule.constrainArea = true;
            rule.area = (int)area.Value;
        }

        var found = AstarPath.active.GetNearest(point, rule);
        if (found?.node == null || Vector3.Distance(found.position, point) > reach)
            return null;
        var mask = ProjectSettings.StandableLayerMask();
        // The walkable surface is a little off the real ground.
        if (!UnityEngine.Physics.Raycast(found.position + Vector3.up * 1.5f, Vector3.down, out var hit, 4f, mask, QueryTriggerInteraction.Ignore))
            return null;
        var place = hit.point;
        if (UnityEngine.Physics.CheckSphere(place + Vector3.up * BodyMiddle, BodyRadius, mask | Solid(actor), QueryTriggerInteraction.Ignore))
            return null;
        return WaterUtilities.WorldPositionDepthInWater(place, false) > DeepWater ? null : place;
    }
}
