using Sons.Gameplay;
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
    private const int TriesEach = 400;
    private const float StepLength = 2f;
    private const int MostSteps = 15;
    private const int GoodSteps = 10;

    private static Vector3 _start;
    private static Vector3 _way;

    /// <summary>Into the nearest place from which the water flows on for 20 m and is deep enough for a log all the way.</summary>
    public static IEnumerable<Step> GoTo()
    {
        World.RequireWorld();
        var me = LocalPlayer.Transform.position;
        var water = LayerMask.NameToLayer("Water");
        var found = new List<(Vector3 Place, Vector3 Way, int Steps, string Text)>();
        int meshes = 0, flat = 0, steep = 0, shallow = 0;
        var colliders = UnityEngine.Object.FindObjectsOfType<MeshCollider>().Where(c => c != null && c.enabled && c.gameObject.layer == water).ToList();
        foreach (var collider in colliders)
        {
            meshes++;
            var bounds = collider.bounds;
            var random = new System.Random(1);
            var here = 0;
            for (var i = 0; i < TriesEach && here < 10; i++)
            {
                var from = new Vector3(bounds.min.x + bounds.size.x * random.NextSingle(), 0f, bounds.min.z + bounds.size.z * random.NextSingle());
                if (!Surface(collider, from, out var point, out var normal))
                    continue;
                var slope = new Vector2(normal.x, normal.z).magnitude;
                var depth = DepthAt(point);
                if (slope <= LeastSlope)
                    flat++;
                else if (slope >= MostSlope)
                    steep++;
                else if (depth is <= Deep or >= 6f)
                    shallow++;
                else
                {
                    here++;
                    var steps = Follow(colliders, point, out var way);
                    found.Add((point, way, steps, FormattableString.Invariant($"\"{collider.name}\", slope {slope:0.000}, {depth:0.0} m deep, flows on for {steps * StepLength:0} m")));
                }
            }
        }

        ConsoleLog.Info($"{found.Count} places in rivers, {found.Count(f => f.Steps >= GoodSteps)} of them long enough; {meshes} waters, left out: {flat} flat, {steep} steep, {shallow} too shallow or too deep");
        if (found.Count == 0)
            throw new CommandFailed("no river found");
        var good = found.Where(f => f.Steps >= GoodSteps).ToList();
        var best = good.Count > 0 ? good.MinBy(f => Vector3.Distance(f.Place, me)) : found.MaxBy(f => f.Steps);
        ConsoleLog.Info($"river {best.Text} at {World.Format(best.Place)}");
        if (best.Steps < GoodSteps)
            throw new CommandFailed("no river here is deep enough for 20 m: this says nothing about the logs");
        (_start, _way) = (best.Place, best.Way);
        // Beside the start and not in the way of the logs.
        return World.GoTo(best.Place - best.Way * 3f + Vector3.up * 0.5f);
    }

    private static float DepthAt(Vector3 surface) => surface.y - Endnight.Environment.TerrainUtilities.GetTerrainHeight(surface);

    private static bool Surface(MeshCollider water, Vector3 at, out Vector3 point, out Vector3 normal)
    {
        var bounds = water.bounds;
        (point, normal) = (default, default);
        if (at.x < bounds.min.x || at.x > bounds.max.x || at.z < bounds.min.z || at.z > bounds.max.z)
            return false;
        at.y = bounds.max.y + 5f;
        if (!water.Raycast(new Ray(at, Vector3.down), out var hit, bounds.size.y + 10f))
            return false;
        (point, normal) = (hit.point, hit.normal);
        return true;
    }

    /// <summary>Downhill along the surface, 2 m at a time, until it is flat, shallow or over.</summary>
    private static int Follow(List<MeshCollider> waters, Vector3 from, out Vector3 way)
    {
        way = Vector3.zero;
        var place = from;
        for (var step = 0; step < MostSteps; step++)
        {
            var on = false;
            var normal = Vector3.zero;
            foreach (var water in waters)
            {
                if (!Surface(water, place, out var point, out var up) || Math.Abs(point.y - place.y) > 1.5f)
                    continue;
                (on, place, normal) = (true, point, up);
                break;
            }

            var down = new Vector3(normal.x, 0f, normal.z);
            if (!on || DepthAt(place) < Deep || down.magnitude is <= LeastSlope or >= MostSlope)
                return step;
            down = down.normalized;
            if (step == 0)
                way = down;
            place += down * StepLength;
        }

        return MostSteps;
    }

    /// <summary>By the game's own command, then laid on the water at the start of the piece of river that was found.</summary>
    public static IEnumerable<Step> Logs(int count)
    {
        World.RequireWorld();
        var before = Near().Select(p => p.GetInstanceID()).ToHashSet();
        DebugConsole.Instance._spawnitem($"{LogId} {count}");
        yield return Step.Wait(1f);
        var fresh = Near().Where(p => !before.Contains(p.GetInstanceID())).Take(count).ToList();
        if (fresh.Count == 0)
            throw new CommandFailed("the game's command made no log near");
        var laid = 0;
        foreach (var log in fresh)
        {
            var body = log.GetComponentInParent<Rigidbody>() ?? log.GetComponentInChildren<Rigidbody>();
            if (body == null || _way == Vector3.zero || Vector3.Distance(LocalPlayer.Transform.position, _start) > 40f)
                continue;
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            // Along the river, one behind the other.
            body.transform.position = _start + _way * (laid * 1.5f) + Vector3.up * 0.4f;
            body.WakeUp();
            laid++;
        }

        yield return Step.Wait(1f);
        ConsoleLog.Info($"{fresh.Count} log(s), {laid} laid into the river at {World.Format(_start)}");
    }

    private static List<PickUp> Near() => UnityEngine.Object.FindObjectsOfType<PickUp>()
        .Where(p => p != null && p._itemId == LogId && Vector3.Distance(p.transform.position, LocalPlayer.Transform.position) < 15f).ToList();
}
