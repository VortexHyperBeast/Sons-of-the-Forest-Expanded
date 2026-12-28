using Endnight.Environment;
using Pathfinding;
using Sons.Ai;
using Sons.Gameplay.ZipLines;
using Sons.TerrainDetail;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Puts up a zipline near the player, as the rope gun does.</summary>
internal static class Rope
{
    private const float High = 3.6f;
    private const float Free = 3f; // Over the ground everywhere on the way.
    private const float CheckTime = 5f;
    private const float Steep = 0.3f; // Down for each metre. More is not better: at the foot of a cliff nobody can stand.

    public static IEnumerable<Step> Put(float length)
    {
        var manager = ZipLineManager._instance;
        if (manager == null)
            throw new CommandFailed("the game has no ziplines yet");
        var before = manager._ziplines == null ? 0 : manager._ziplines.Count;
        Vector3 a = default, b = default;
        var best = float.NegativeInfinity;
        for (var degrees = 0; degrees < 360; degrees += 10)
        {
            for (var away = 6f; away <= 18f; away += 6f)
            {
                var way = Quaternion.Euler(0f, degrees, 0f) * Vector3.forward;
                var (from, to) = (Over(World.Position + way * away), Over(World.Position + way * (away + length)));
                var down = Math.Min(from.y - to.y, length * Steep) - Math.Max(0f, from.y - to.y - length * Steep);
                if (down > best && CanStand(from) && CanStand(to) && IsFree(from, to))
                    (a, b, best) = (from, to, down);
            }
        }

        // Up a little is fine too: they start at the higher end.
        if (float.IsNegativeInfinity(best))
            throw new CommandFailed($"no free line of {length:0} m around here, go somewhere else");
        manager.CreateZipLine(a, b, true, default(WorldLocatorId), default(WorldLocatorId));
        yield return Step.Until("the zipline to be there", CheckTime, () => manager._ziplines != null && manager._ziplines.Count > before);
        ConsoleLog.Info(FormattableString.Invariant($"zipline of {Vector3.Distance(a, b):0} m, {a.y - b.y:0.0} m down, from {a.x:0} {a.y:0} {a.z:0} to {b.x:0} {b.y:0} {b.z:0}"));
    }

    private static Vector3 Over(Vector3 place)
    {
        place.y = TerrainUtilities.GetTerrainHeight(place) + High;
        return place;
    }

    private static bool CanStand(Vector3 end)
    {
        AiUtilities.GetClosestNavMeshPoint(end + Vector3.down * High, (GraphMask)AiUtilities.TerrainNavGraphMask, 1.5f, out var walkable, false);
        return walkable;
    }

    private static bool IsFree(Vector3 a, Vector3 b)
    {
        for (var i = 1; i < 20; i++)
        {
            var point = Vector3.Lerp(a, b, i / 20f);
            if (point.y - TerrainUtilities.GetTerrainHeight(point) < Free)
                return false;
        }

        return !UnityEngine.Physics.Linecast(a, b) && !UnityEngine.Physics.Linecast(a + Vector3.down * 1.8f, b + Vector3.down * 1.8f);
    }
}
