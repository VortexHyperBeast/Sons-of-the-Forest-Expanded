using Sons.Ai;
using Sons.Ai.Vail;
using Sons.Physics;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Sets up a fight. Spawned cannibals wander off, so tests bring them to the players right before they are needed.</summary>
internal static class Enemies
{
    private const float Around = 120f;
    private const float WaitingDistance = 52f;

    public static IEnumerable<Step> Run(string[] words)
    {
        if (words.FirstOrDefault() != "seen")
            World.RequireHost();
        var number = words.Length > 1 && int.TryParse(words[1], out var n) && n > 0 ? n : 0;
        return words.FirstOrDefault() switch
        {
            "near" => Near(number == 0 ? 20 : number),
            "angry" => Near(number == 0 ? 20 : number, true),
            "calm" => Calm(number == 0 ? 2 : number),
            "hurt" => Hurt(number is > 0 and < 100 ? number : 25),
            "ahead" => Ahead(words.Skip(1).ToArray()),
            "clear" => Clear(),
            "seen" => Seen(Math.Max(1, number)),
            _ => throw new CommandFailed("enemies near [how many], enemies angry [how many], enemies calm 2, enemies hurt 25 (percent of health left), enemies ahead 10 30 60 (metres), enemies clear or enemies seen 3"),
        };
    }

    private static Vector3 Me => LocalPlayer.Transform.position;

    private static List<VailActor> Living() => VailActorManager.GetActiveActors()
        .Where(a => a != null && a.ClassId == VailActorClassId.Cannibal && !a.IsDead() && Vector3.Distance(a.transform.position, Me) < Around)
        .OrderBy(a => Vector3.Distance(a.transform.position, Me)).ToList();

    /// <summary>Between the players if they are close to each other, else around this one.</summary>
    private static Vector3 Middle()
    {
        if (World.ConnectedGuests() == 0)
            return Me;
        var partner = World.Partner().position;
        return Vector3.Distance(partner, Me) < 40f ? (partner + Me) / 2f : Me;
    }

    private static IEnumerable<Step> Near(int most, bool provoked = false)
    {
        var enemies = Living().Take(most).ToList();
        if (enemies.Count == 0)
            throw new CommandFailed($"no living cannibal within {Around:0} m");
        var middle = Middle();
        foreach (var enemy in enemies)
        {
            Put(enemy, middle, new Vector2(11f, 16f));
            enemy.SetCurrentState(State.Combat, false);
            if (provoked)
            {
                Stat(enemy, "AngerStat", 85f);
                Stat(enemy, "FearStat", 0f);
            }
        }

        yield return Step.Wait(1f);
        ConsoleLog.Info($"{enemies.Count} brought: {Describe(enemies)}");
    }

    /// <summary>The furthest of them wait behind the nearest one and know of nothing: the ones he can fetch.</summary>
    private static IEnumerable<Step> Calm(int count)
    {
        var enemies = Living();
        if (enemies.Count <= count)
            throw new CommandFailed($"only {enemies.Count} living cannibals within {Around:0} m, one must stay in the fight");
        var way = enemies[0].transform.position - Me;
        way.y = 0f;
        var calm = enemies.Skip(enemies.Count - count).ToList();
        var waiting = WaitingPlace(way.normalized);
        foreach (var enemy in calm)
        {
            enemy.InterruptCurrentAction(InterruptReason.Unknown);
            enemy.SetCurrentState(State.World, false);
            Put(enemy, waiting, new Vector2(0f, 5f));
            // What he saw and wanted would bring him right back.
            enemy.ClearSeenCache();
            Stat(enemy, "AngerStat", 0f);
            Stat(enemy, "FearStat", 0f);
            enemy.SetCurrentState(State.World, false);
        }

        yield return Step.Wait(0.5f);
        ConsoleLog.Info($"{count} wait: {Describe(calm)}");
        if (calm.Any(a => a == null || a.GetState()?._name != "World"))
            throw new CommandFailed("they noticed the fight again, so the checks for help and for joining prove nothing now");
    }

    /// <summary>Straight behind the nearest one, or as little beside that as the water allows.</summary>
    private static Vector3 WaitingPlace(Vector3 way)
    {
        foreach (var turn in new[] { 0f, 25f, -25f, 50f, -50f, 80f, -80f, 120f, -120f, 180f })
        {
            var place = Endnight.Environment.TerrainUtilities.GetTerrainPosition(Me + Quaternion.Euler(0f, turn, 0f) * way * WaitingDistance);
            if (DryPlace(place, new Vector2(0f, 5f)) is { } dry)
                return dry;
        }

        throw new CommandFailed($"no dry ground {WaitingDistance:0} m from this player");
    }

    /// <summary>One at each distance, side by side in front of the camera, for a picture. Straight ahead stays free for a companion. They do not stay there for long.</summary>
    private static IEnumerable<Step> Ahead(string[] words)
    {
        var distances = words.Select(w => World.TryNumber(w, out var d) && d is >= 3 and <= 100 ? d : throw new CommandFailed("enemies ahead 10 30 60")).ToList();
        var enemies = Living();
        if (distances.Count == 0 || enemies.Count < distances.Count)
            throw new CommandFailed($"{enemies.Count} living cannibals within {Around:0} m for {distances.Count} places");
        var eye = LocalPlayer.MainCamTr;
        var way = eye.forward;
        way.y = 0f;
        way.Normalize();
        // Water, a rock or a thicket may be in the way: then the player turns to where all have room and can be seen.
        var (best, turned, seen) = (new List<Vector3>(), 0f, -1);
        foreach (var turn in new[] { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f })
        {
            var places = PlacesAhead(distances, Quaternion.Euler(0f, turn, 0f) * way);
            var visible = places.Count(p => InSight(eye.position, p + Vector3.up * 1.3f));
            if (places.Count == distances.Count && visible > seen)
                (best, turned, seen) = (places, turn, visible);
            if (seen == distances.Count)
                break;
        }

        if (seen < 0)
            throw new CommandFailed($"no dry ground at all these distances in any direction from {World.Format(Me)}");
        if (turned != 0f)
        {
            var rotation = Quaternion.LookRotation(Quaternion.Euler(0f, turned, 0f) * way);
            var until = Time.realtimeSinceStartup + 0.5f;
            yield return Step.WaitUpTo(1f, () =>
            {
                LocalPlayer.SetLookRotation(rotation, false, false);
                return Time.realtimeSinceStartup > until;
            });
        }

        for (var i = 0; i < distances.Count; i++)
        {
            if (enemies[i] == null)
                throw new CommandFailed("one of them is gone");
            enemies[i].InterruptCurrentAction(InterruptReason.Unknown);
            Face(enemies[i], best[i]);
        }

        yield return Step.Wait(0.4f);
        var hidden = enemies.Take(distances.Count).Count(e => e != null && Physics.Linecast(eye.position + eye.forward, e.transform.position + Vector3.up * 1.3f, out var hit) && hit.transform.root != e.transform.root);
        ConsoleLog.Info($"{Describe(enemies.Take(distances.Count).ToList())}; {hidden} hidden behind something, the player turned by {turned:0} degrees");
    }

    /// <summary>Somebody who still stands there from the last time hides nothing.</summary>
    private static bool InSight(Vector3 eye, Vector3 place) => !Physics.Linecast(eye + (place - eye).normalized, place, out var hit) || hit.transform.GetComponentInParent<VailActor>() != null;

    /// <summary>One place for each distance next to each other in this direction. Less than all if there is no room.</summary>
    private static List<Vector3> PlacesAhead(List<float> distances, Vector3 way)
    {
        var places = new List<Vector3>();
        for (var i = 0; i < distances.Count; i++)
        {
            Vector3? found = null;
            foreach (var length in new[] { 1f, 0.9f, 1.1f, 0.8f })
            foreach (var aside in new[] { 0f, 4f, -4f })
            {
                var side = Quaternion.Euler(0f, (i == 0 ? -14f : 2f + 10f * i) + aside, 0f) * way;
                found ??= DryPlace(Endnight.Environment.TerrainUtilities.GetTerrainPosition(Me + side * (distances[i] * length)), new Vector2(0f, 2f), 4);
            }

            if (found == null)
                break;
            places.Add(found.Value);
        }

        return places;
    }

    private static IEnumerable<Step> Hurt(int percent)
    {
        var enemy = Living().FirstOrDefault(a => a.GetHealth() > a.GetMaxHealth() * Math.Min(percent + 25, 99) / 100f && a.GetState()?._name != "Dying") ?? throw new CommandFailed("nobody with more health is here");
        var damage = enemy.GetHealth() - enemy.GetMaxHealth() * percent / 100f;
        enemy._damageByPlayer += damage;
        enemy.DamageActor(damage, false);
        yield return Step.Wait(0.5f);
        ConsoleLog.Info($"hurt: {Describe(new List<VailActor> { enemy })}");
        if (enemy == null || enemy.IsDead())
            throw new CommandFailed("he died of it");
    }

    /// <summary>So that nobody of the last test disturbs the next one. Not counted as killed by a player.</summary>
    private static IEnumerable<Step> Clear()
    {
        var before = Living().Count;
        for (var tries = 0; tries < 4 && Living().Count > 0; tries++)
        {
            foreach (var enemy in Living())
                enemy.DamageActor(enemy.GetHealth() + 1f, false);
            yield return Step.WaitUpTo(4f, () => Living().Count == 0);
        }

        var left = Living();
        if (left.Count > 0)
            throw new CommandFailed($"still alive: {Describe(left)}");
        ConsoleLog.Info($"{before} removed");
    }

    /// <summary>On the guest: the fight must be visible there too, and move.</summary>
    private static IEnumerable<Step> Seen(int least)
    {
        World.RequireWorld();
        yield return Step.Until($"{least} living cannibals near this player", 20f, () => Living().Count >= least);
        var before = Living().Where(a => a != null).ToDictionary(a => a.Pointer, a => a.transform.position);
        yield return Step.Wait(4f);
        var now = Living();
        var moved = now.Count(a => before.TryGetValue(a.Pointer, out var place) && Vector3.Distance(place, a.transform.position) > 0.5f);
        if (moved == 0)
            throw new CommandFailed($"none of {now.Count} moved in 4 s: {Describe(now)}");
        ConsoleLog.Info($"{moved} of {now.Count} moved in 4 s: {Describe(now)}");
    }

    private static void Put(VailActor enemy, Vector3 middle, Vector2 ring)
    {
        var place = DryPlace(middle, ring) ?? throw new CommandFailed($"no dry ground {ring.x:0} to {ring.y:0} m around {World.Format(middle)}");
        Face(enemy, place);
    }

    private static void Face(VailActor enemy, Vector3 place)
    {
        var look = Me - place;
        look.y = 0f;
        enemy.SetPositionAndRotation(place, look == Vector3.zero ? enemy.transform.rotation : Quaternion.LookRotation(look), true);
    }

    /// <summary>For a player: a place next to the partner, but not beside him. Alone: dry ground close by.</summary>
    public static Vector3 Apart()
    {
        if (BoltNetwork.isServer && World.ConnectedGuests() == 0)
        {
            World.RequireWorld();
            var near = DryPlace(Me, new Vector2(2f, 25f)) ?? DryPlace(Me, new Vector2(25f, 90f)) ?? throw new CommandFailed("no dry ground around this player");
            return near + Vector3.up * 0.5f;
        }

        var partner = World.Partner().position;
        var place = DryPlace(partner, new Vector2(13f, 16f)) ?? DryPlace(partner, new Vector2(8f, 25f)) ?? throw new CommandFailed("no dry ground around the partner");
        return place + Vector3.up * 0.5f;
    }

    internal static Vector3? DryPlace(Vector3 middle, Vector2 ring, int most = 30)
    {
        for (var tries = 0; tries < most; tries++)
        {
            if (AiUtilities.RandomPointOnNavMeshRing(middle, ring, out var place, true) && WaterUtilities.WorldPositionDepthInWater(place, false) < 0.2f)
                return place;
        }

        return null;
    }

    private static void Stat(VailActor enemy, string name, float value)
    {
        var stats = enemy.GetStatsManager()?.GetStatsManager()?.Stats;
        if (stats == null)
            return;
        foreach (var stat in stats)
        {
            if (stat != null && (string.IsNullOrEmpty(stat._statName) ? stat.GetName() : stat._statName) == name)
                stat._currentValue = value;
        }
    }

    private static string Describe(List<VailActor> enemies) => string.Join(", ", enemies.Where(a => a != null).Select(a =>
        FormattableString.Invariant($"{a.TypeId} {a.UniqueId} {Vector3.Distance(a.transform.position, Me):0} m, {a.GetState()?._name}, {a.GetHealth():0} health")));
}
