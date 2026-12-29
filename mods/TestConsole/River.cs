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
    private const float DeepOnTheWay = 0.6f; // A log floats.
    private const float LeastSlope = 0.005f; // A lake is flat.
    private const float MostSlope = 0.15f; // No waterfall.
    private const int TriesEach = 400;
    private const float StepLength = 2f;
    private const int MostSteps = 15;
    private const int GoodSteps = 8; // The test wants 12 m.
    private const int FlatSteps = 3; // Rivers have flat pieces: there a log goes on as before.
    private const int MostSlopes = 40;

    private static Vector3 _start;
    private static Vector3 _way;

    /// <summary>Into the nearest place from which the water flows on for 16 m and is deep enough for a log all the way.</summary>
    public static IEnumerable<Step> GoTo()
    {
        World.RequireWorld();
        var me = LocalPlayer.Transform.position;
        var water = LayerMask.NameToLayer("Water");
        var found = new List<(Vector3 Place, Vector3 Way, int Steps, string Text)>();
        int meshes = 0, flat = 0, steep = 0, shallow = 0, deep = 0;
        var slopes = new List<(MeshCollider Water, Vector3 Place)>();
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
                if (Judge(collider, point, normal))
                    here++;
            }
        }

        // Rivers are narrow, so few of the tries above hit one. Around each slope that was hit it is looked at closely.
        foreach (var (collider, middle) in slopes.OrderBy(s => Vector3.Distance(s.Place, me)).ToList())
        {
            for (var x = -12; x <= 12; x += 3)
            {
                for (var z = -12; z <= 12; z += 3)
                {
                    if ((x != 0 || z != 0) && Surface(collider, middle + new Vector3(x, 0f, z), out var point, out var normal))
                        Judge(collider, point, normal);
                }
            }

            if (found.Count(f => f.Steps >= GoodSteps) >= 5)
                break;
        }

        bool Judge(MeshCollider collider, Vector3 point, Vector3 normal)
        {
            var slope = new Vector2(normal.x, normal.z).magnitude;
            var depth = DepthAt(point);
            if (slope <= LeastSlope)
                flat++;
            else if (slope >= MostSlope)
                steep++;
            else
            {
                if (slopes.Count < MostSlopes && slopes.All(s => Vector3.Distance(s.Place, point) > 15f))
                    slopes.Add((collider, point));
                if (depth <= Deep)
                    shallow++;
                else if (depth >= 6f)
                    deep++;
                else
                {
                    var steps = Follow(colliders, point, out var way);
                    found.Add((point, way, steps, FormattableString.Invariant($"\"{collider.name}\", slope {slope:0.000}, {depth:0.0} m deep, flows on for {steps * StepLength:0} m")));
                    return true;
                }
            }

            return false;
        }

        ConsoleLog.Info($"{found.Count} places in rivers, {found.Count(f => f.Steps >= GoodSteps)} of them long enough; {meshes} waters, left out: {flat} flat, {steep} steep, {shallow} too shallow, {deep} too deep; {slopes.Count} slopes looked at closely");
        foreach (var other in found.OrderByDescending(f => f.Steps).Take(4))
            ConsoleLog.Info($"possible: {other.Text} at {World.Format(other.Place)}");
        if (found.Count == 0)
            throw new CommandFailed("no river found");
        var good = found.Where(f => f.Steps >= GoodSteps).ToList();
        var best = good.Count > 0 ? good.MinBy(f => Vector3.Distance(f.Place, me)) : found.MaxBy(f => f.Steps);
        ConsoleLog.Info($"river {best.Text} at {World.Format(best.Place)}");
        if (best.Steps < GoodSteps)
            throw new CommandFailed("no river here is deep enough for 16 m: this says nothing about the logs");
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

    /// <summary>Downhill along the surface, 2 m at a time, until it is flat for long, shallow or over.</summary>
    private static int Follow(List<MeshCollider> waters, Vector3 from, out Vector3 way)
    {
        way = Vector3.zero;
        var place = from;
        var last = Vector3.zero;
        var flat = 0;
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
            if (!on || DepthAt(place) < DeepOnTheWay || down.magnitude >= MostSlope)
                return step - flat;
            if (down.magnitude > LeastSlope)
                (last, flat) = (down.normalized, 0);
            else if (++flat > FlatSteps || last == Vector3.zero)
                return step + 1 - flat;
            down = last;
            if (step == 0)
                way = down;
            place += down * StepLength;
        }

        return MostSteps - flat;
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
