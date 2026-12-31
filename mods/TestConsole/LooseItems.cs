using Sons.Gameplay;
using TheForest.Items.Utils;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Loose items on the ground: "items count", "items scatter Log 100 far", "items clear".</summary>
internal static class LooseItems
{
    private const int PerStep = 20;
    private const float NearFrom = 6f, NearTo = 30f, FarFrom = 60f, FarTo = 100f;
    private const int Most = 2000;

    public static IEnumerable<Step> Run(string[] words)
    {
        switch (words.FirstOrDefault())
        {
            case null or "count":
                ConsoleLog.Info(Count());
                return Array.Empty<Step>();
            case "clear":
                return Clear();
            case "scatter" when words.Length >= 3 && int.TryParse(words[2], out var count) && count is > 0 and <= Most:
                return Scatter(words[1], count, words.Length > 3 && words[3] == "far");
            default:
                throw new CommandFailed($"items count, items clear or items scatter Log 100 near|far (up to {Most})");
        }
    }

    private static SpawnedObjectManager Manager()
    {
        World.RequireWorld();
        var manager = SpawnedObjectManager._instance;
        return manager != null ? manager : throw new CommandFailed("the game keeps no loose items here");
    }

    /// <summary>Per kind: how many there are, the limit, how many lie near and how many the physics still moves.</summary>
    private static string Count()
    {
        var lists = Manager()._types;
        var player = LocalPlayer.Transform.position;
        var parts = new List<string>();
        for (var i = 0; i < lists.Count; i++)
        {
            var list = lists[i];
            int all = 0, near = 0, awake = 0;
            for (var j = 0; j < list._spawnedObjects.Count; j++)
            {
                var item = list._spawnedObjects[j];
                if (item == null)
                    continue;
                all++;
                if (Vector3.Distance(item.position, player) < 40f)
                    near++;
                var body = item.GetComponent<Rigidbody>();
                if (body != null && !body.isKinematic && !body.IsSleeping())
                    awake++;
            }

            parts.Add($"{list._type} {all} of {list._maxSpawned} ({near} near, {awake} awake)");
        }

        return "items: " + string.Join("; ", parts);
    }

    private static int Total()
    {
        var lists = Manager()._types;
        var total = 0;
        for (var i = 0; i < lists.Count; i++)
            total += lists[i]._spawnedObjects.Count;
        return total;
    }

    private static IEnumerable<Step> Scatter(string name, int count, bool far)
    {
        World.RequireHost();
        var data = World.FindItem(name);
        var before = Total();
        var random = new System.Random(count);
        int made = 0, noGround = 0;
        while (made + noGround < count)
        {
            var center = LocalPlayer.Transform.position;
            for (var n = 0; n < PerStep && made + noGround < count; n++)
            {
                var angle = (float)(random.NextDouble() * Math.PI * 2);
                var distance = (far ? FarFrom : NearFrom) + (float)random.NextDouble() * (far ? FarTo - FarFrom : NearTo - NearFrom);
                var from = center + new Vector3(Mathf.Cos(angle) * distance, 60f, Mathf.Sin(angle) * distance);
                if (!Physics.Raycast(from, Vector3.down, out var hit, 200f))
                {
                    noGround++;
                    continue;
                }

                ItemUtils.SpawnItemPickup(data, hit.point + Vector3.up * 0.7f, Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f), Vector3.zero,
                    false, true, false, true, null, null, 1, new Il2CppSystem.Nullable<Vector3>(), new Il2CppSystem.Nullable<Vector3>(), false, false);
                made++;
            }

            yield return Step.Wait(0.1f);
        }

        yield return Step.Wait(3f);
        ConsoleLog.Info($"scattered {made} {data.Name} {(far ? "far" : "near")}{(noGround > 0 ? $", no ground for {noGround}" : "")}; the game now keeps {Total()} loose items (before: {before})");
        ConsoleLog.Info(Count());
        if (made == 0)
            throw new CommandFailed("nothing could be put down");
        // Round of test-run420: thousands lay there and 0 were counted, so no limit was ever at work and the part "passed".
        if (Total() == 0)
        {
            // Things put themselves on the game's list by this mark (read in the calls).
            var marked = UnityEngine.Object.FindObjectsOfType<SpawnedObjectTag>().Count;
            throw new CommandFailed($"{made} lie there but the game counts none of them, so its limit proves nothing here; {marked} thing(s) near carry its mark for counting");
        }
    }

    private static IEnumerable<Step> Clear()
    {
        World.RequireHost();
        var manager = Manager();
        var lists = manager._types;
        var removed = 0;
        for (var i = 0; i < lists.Count; i++)
        {
            var items = new List<Transform>();
            for (var j = 0; j < lists[i]._spawnedObjects.Count; j++)
                items.Add(lists[i]._spawnedObjects[j]);
            foreach (var item in items.Where(t => t != null))
            {
                manager.ClearObject(item, false);
                removed++;
            }
        }

        yield return Step.Wait(1f);
        ConsoleLog.Info($"removed {removed} loose items");
        ConsoleLog.Info(Count());
    }
}
