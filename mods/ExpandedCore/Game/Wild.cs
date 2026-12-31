using Endnight.Environment;
using Endnight.Utilities;
using Pathfinding;
using Sons.Ai;
using Sons.Ai.Vail;
using Sons.Physics;
using Sons.StatSystem;
using UnityEngine;

namespace ExpandedCore;

/// <summary>What the features with new creatures share: where players are, where somebody can live, and who is there.</summary>
internal static class Wild
{
    private const float Outdoors = 4f;
    private const float Dry = 0.3f;

    /// <summary>Players under the open sky. Nobody appears because of a player in a cave.</summary>
    public static List<Vector3> PlayersOutside()
    {
        var found = new List<Vector3>();
        foreach (var location in PlayerLocation._players)
        {
            if (location == null || !location.IsActive || location.AreaMask != 0)
                continue;
            var place = location.transform.position;
            if (TerrainUtilities.GetTerrainHeight(place) - place.y < Outdoors)
                found.Add(place);
        }

        return found;
    }

    /// <summary>Walkable dry ground close to a point of the map, null when there is none.</summary>
    public static Vector3? Ground(Vector3 near, float reach)
    {
        near.y = TerrainUtilities.GetTerrainHeight(near);
        var rule = new NNConstraint { graphMask = (GraphMask)AiUtilities.TerrainNavGraphMask, constrainWalkability = true, walkable = true, constrainDistance = true };
        var found = AstarPath.active.GetNearest(near, rule);
        if (found?.node == null || Vector3.Distance(found.position, near) > reach)
            return null;
        var place = found.position;
        place.y = TerrainUtilities.GetTerrainHeight(place);
        return Mathf.Abs(place.y - found.position.y) < 2f && WaterUtilities.WorldPositionDepthInWater(place, false) < Dry ? place : null;
    }

    /// <summary>On a ring around a point, and not on an island from which nobody can walk away.</summary>
    public static Vector3? OnRing(Vector3 middle, float least, float most)
    {
        var way = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * Vector3.forward * UnityEngine.Random.Range(least, most);
        if (Ground(middle + way, 12f) is not { } place || Vector3.Distance(place, middle) < least * 0.8f)
            return null;
        var (here, there) = (AreaAt(place), AreaAt(middle));
        return here == null || there == null || here == there ? place : null;
    }

    /// <summary>The same number for all ground one can walk between, null where there is none.</summary>
    public static uint? AreaAt(Vector3 place) => AiUtilities.GetNearestNode(place, (GraphMask)AiUtilities.TerrainNavGraphMask, false)?.node?.Area;

    /// <summary>Next to somebody on a rock or a steep slope: the game gives up a way that ends too far from its goal.</summary>
    public static Vector3 WayTo(Vector3 from, Vector3 to)
    {
        var here = AreaAt(from);
        foreach (var away in new[] { 0f, 3f, 6f })
        {
            for (var turn = 0; turn < (away == 0f ? 1 : 6); turn++)
            {
                // The side he comes from first.
                var side = from - to;
                side.y = 0f;
                var angle = (turn + 1) / 2 * 60f * (turn % 2 == 0 ? 1f : -1f);
                if (Ground(to + Quaternion.Euler(0f, angle, 0f) * side.normalized * away, 3f) is { } place && (here == null || AreaAt(place) == here))
                    return place;
            }
        }

        return to;
    }

    /// <summary>A new character of the game's own world: it walks about, is saved and gets a body when a player comes near.</summary>
    /// <param name="family">0 for a new one of his own.</param>
    public static WorldSimActor Spawn(VailActorTypeId type, Vector3 place, int family = 0)
    {
        var prefab = SonsSdk.ActorTools.GetPrefab(type);
        if (prefab == null)
            throw new InvalidOperationException($"the game has no {type}");
        var world = VailWorldSimulation.Instance();
        var data = world.SpawnActor(prefab, place, GraphMask.everything, null, State.World, family == 0 ? VailWorldSimulation.NewFamily() : family, 0);
        if (data == null)
            return null;
        data.SetKeepAboveTerrain(true);
        data.SetGraphMask((GraphMask)AiUtilities.TerrainNavGraphMask);
        return data;
    }

    /// <summary>Kelvin or Virginia, also without a body. Looks through everybody: not often.</summary>
    public static WorldSimActor Find(VailActorTypeId type)
    {
        var world = VailWorldSimulation.Instance();
        if (world == null)
            return null;
        foreach (var actor in world._actors)
        {
            if (actor != null && actor.TypeId == type && actor.IsLiving())
                return actor;
        }

        return null;
    }

    /// <summary>On both sides of the network the same, unlike the unique id. Empty when there is no network.</summary>
    public static string NetOf(VailActor actor)
    {
        if (!BoltNetwork.isRunning)
            return "";
        var entity = actor.GetComponent<BoltEntity>();
        return entity != null && entity.isAttached ? entity.networkId.PackedValue.ToString("x") : "";
    }

    public static Stat StatOf(VailActor actor, string name)
    {
        var stats = actor.GetStatsManager()?.GetStatsManager()?.Stats;
        if (stats == null)
            return null;
        foreach (var stat in stats)
        {
            if (stat != null && (string.IsNullOrEmpty(stat._statName) ? stat.GetName() : stat._statName) == name)
                return stat;
        }

        return null;
    }

    /// <summary>For tests.</summary>
    public static string StatNames(VailActor actor)
    {
        var names = new List<string>();
        if (actor.GetStatsManager()?.GetStatsManager()?.Stats is { } stats)
        {
            foreach (var stat in stats)
                names.Add(stat == null ? "-" : string.IsNullOrEmpty(stat._statName) ? stat.GetName() : stat._statName);
        }

        return string.Join(" ", names);
    }

    /// <summary>Somebody who fights near this place, or is about to. Friends and those who run home are none.</summary>
    public static List<(VailActor Actor, Vector3 Place)> Enemies(Vector3 near, float reach)
    {
        var found = new List<(VailActor, Vector3)>();
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || actor.ClassId is not (VailActorClassId.Cannibal or VailActorClassId.Creepy))
                continue;
            var place = actor.transform.position;
            if (Vector3.Distance(place, near) < reach && !actor.IsDead() && actor.IsInCombatAwareState() && !Peace.IsCalm(actor) && !Tribes.RunsHome(actor))
                found.Add((actor, place));
        }

        return found;
    }

    /// <summary>For tests: the player is suddenly somewhere on a ring around a place.</summary>
    public static string PutPlayer(Vector3 middle, float distance)
    {
        for (var i = 0; i < 12; i++)
        {
            if (OnRing(middle, distance * 0.9f, distance * 1.1f) is not { } place)
                continue;
            TheForest.Utils.LocalPlayer.Transform.position = place + Vector3.up * 0.7f;
            return FormattableString.Invariant($"PASS the player is {Vector3.Distance(place, middle):0} m away now");
        }

        return "FAIL no dry ground at this distance";
    }

    public static bool HasBody(VailActor actor, int id) => actor != null && actor.isActiveAndEnabled && actor.UniqueId == id;
}
