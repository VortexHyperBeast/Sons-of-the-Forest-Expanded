using Sons.Physics;
using TheForest;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Finds a river and drops logs into it, to test how it carries them.</summary>
internal static class River
{
    private const int LogId = 78;
    private const float Deep = 0.8f;
    private const float LeastSlope = 0.005f; // A lake is flat.
    private const float MostSlope = 0.15f; // No waterfall.
    private const int TriesEach = 40;

    /// <summary>Into the nearest place where water flows and is deep enough for a log.</summary>
    public static IEnumerable<Step> GoTo()
    {
        World.RequireWorld();
        var me = LocalPlayer.Transform.position;
        var water = LayerMask.NameToLayer("Water");
        var found = new List<(Vector3 Place, string Text)>();
        foreach (var collider in UnityEngine.Object.FindObjectsOfType<MeshCollider>())
        {
            if (collider == null || !collider.enabled || collider.gameObject.layer != water)
                continue;
            var bounds = collider.bounds;
            var random = new System.Random(1);
            for (var i = 0; i < TriesEach; i++)
            {
                var from = new Vector3(bounds.min.x + bounds.size.x * random.NextSingle(), bounds.max.y + 5f, bounds.min.z + bounds.size.z * random.NextSingle());
                if (!collider.Raycast(new Ray(from, Vector3.down), out var hit, bounds.size.y + 10f))
                    continue;
                var slope = new Vector2(hit.normal.x, hit.normal.z).magnitude;
                var depth = hit.point.y - Endnight.Environment.TerrainUtilities.GetTerrainHeight(hit.point);
                if (slope is > LeastSlope and < MostSlope && depth is > Deep and < 6f)
                    found.Add((hit.point, FormattableString.Invariant($"\"{collider.name}\", slope {slope:0.000}, {depth:0.0} m deep")));
            }
        }

        ConsoleLog.Info($"{found.Count} places in rivers");
        if (found.Count == 0)
            throw new CommandFailed("no river found");
        var nearest = found.MinBy(f => Vector3.Distance(f.Place, me));
        ConsoleLog.Info($"river {nearest.Text} at {World.Format(nearest.Place)}");
        return World.GoTo(nearest.Place + Vector3.up * 0.5f);
    }

    /// <summary>By the game's own command, in front of this player.</summary>
    public static IEnumerable<Step> Logs(int count)
    {
        World.RequireWorld();
        DebugConsole.Instance._spawnitem($"{LogId} {count}");
        yield return Step.Wait(2f);
        ConsoleLog.Info($"{count} log(s) at {World.Format(LocalPlayer.Transform.position)}");
    }
}
