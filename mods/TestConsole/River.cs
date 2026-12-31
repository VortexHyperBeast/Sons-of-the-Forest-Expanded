using ExpandedCore;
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
    private const float StepLength = 2f;
    private const int MostSteps = 40;
    private const int GoodSteps = 8; // The test wants 12 m.
    private const float AboveTheWater = 15f;

    /// <summary>
    /// Starts of long, wide and deep pieces of the island's rivers, read from the game's own files (scene Site02StreamsAndLakes).
    /// A river there is a row of tilted boxes, each one looking down the river.
    /// </summary>
    private static readonly (string Name, Vector3 Place)[] Known =
    {
        ("StreamC", new Vector3(-998.7f, 116.0f, -92.8f)),
        ("StreamF", new Vector3(-983.4f, 225.5f, -656.2f)),
        ("StreamV", new Vector3(1755.3f, 22.3f, -139.4f)),
        ("StreamU", new Vector3(1612.4f, 38.4f, -13.0f)),
        ("StreamE", new Vector3(-1420.8f, 20.9f, 374.8f)),
        ("StreamH", new Vector3(-1120.7f, 49.0f, 722.6f)),
        ("StreamC", new Vector3(-1047.9f, 149.7f, -298.6f)),
        ("StreamB", new Vector3(-856.7f, 116.2f, -18.2f)),
    };

    private static int _first; // The place that was good is taken again, so that the parts of the test can be compared.
    private static Vector3 _start;
    private static Vector3 _way;

    /// <summary>To the first known river that is deep enough for a log for 16 m, one after the other.</summary>
    public static IEnumerable<Step> GoTo()
    {
        World.RequireWorld();
        for (var i = 0; i < Known.Length; i++)
        {
            var at = (_first + i) % Known.Length;
            var (name, place) = Known[at];
            World.Jump(place + Vector3.up);
            yield return Step.Wait(2f);
            var steps = Follow(place, out var start, out var way, out var text);
            ConsoleLog.Info($"river {name} at {World.Format(place)}: {text}");
            if (steps < GoodSteps)
                continue;
            (_first, _start, _way) = (at, start, way);
            // Beside the start and not in the way of the logs.
            foreach (var step in World.GoTo(start - way * 3f + Vector3.up * 0.5f))
                yield return step;
            yield break;
        }

        _way = Vector3.zero;
        throw new CommandFailed($"none of {Known.Length} known rivers is deep enough for 16 m: this says nothing about the logs");
    }

    private static float DepthAt(Vector3 surface) => surface.y - Endnight.Environment.TerrainUtilities.GetTerrainHeight(surface);

    /// <summary>Down the river, 2 m at a time and near its middle. The longest piece that is deep enough all the way.</summary>
    private static int Follow(Vector3 from, out Vector3 start, out Vector3 way, out string text)
    {
        var water = 1 << LayerMask.NameToLayer("Water");
        (start, way) = (from, Vector3.zero);
        var place = from;
        int longest = 0, length = 0, steps = 0;
        var deepest = 0f;
        var (runStart, runWay) = (from, Vector3.zero);
        var end = "80 m looked at";
        for (; steps < MostSteps; steps++)
        {
            if (!Physics.Raycast(place + Vector3.up * AboveTheWater, Vector3.down, out var hit, AboveTheWater * 2f, water, QueryTriggerInteraction.Collide))
            {
                end = "no more water";
                break;
            }

            var box = hit.collider;
            if (!RiverRules.IsRiver(box.name))
            {
                end = $"then \"{box.name}\"";
                break;
            }

            var down = box.transform.forward;
            down.y = 0f;
            down = down.normalized;
            place = hit.point;
            var depth = DepthAt(place);
            deepest = Math.Max(deepest, depth);
            if (depth < (length == 0 ? Deep : DeepOnTheWay))
                length = 0;
            else
            {
                if (length == 0)
                    (runStart, runWay) = (place, down);
                if (++length > longest)
                    (longest, start, way) = (length, runStart, runWay);
            }

            var right = new Vector3(down.z, 0f, -down.x);
            var off = Vector3.Dot(box.bounds.center - place, right);
            place += down * StepLength + right * Math.Clamp(off * 0.3f, -1f, 1f);
        }

        text = FormattableString.Invariant($"followed for {steps * StepLength:0} m ({end}), falls {from.y - place.y:0.0} m, up to {deepest:0.0} m deep, deep enough for {longest * StepLength:0} m from {World.Format(start)}");
        return longest;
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
