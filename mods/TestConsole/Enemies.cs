using Sons.Ai;
using Sons.Ai.Vail;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedTestConsole;

/// <summary>Sets up a fight. Spawned cannibals wander off, so tests bring them to the players right before they are needed.</summary>
internal static class Enemies
{
    private const float Around = 120f;
    private const float WaitingDistance = 42f;

    public static IEnumerable<Step> Run(string[] words)
    {
        if (words.FirstOrDefault() != "seen")
            World.RequireHost();
        var number = words.Length > 1 && int.TryParse(words[1], out var n) && n > 0 ? n : 0;
        return words.FirstOrDefault() switch
        {
            "near" => Near(number == 0 ? 20 : number),
            "calm" => Calm(number == 0 ? 2 : number),
            "hurt" => Hurt(number is > 0 and < 100 ? number : 25),
            "clear" => Clear(),
            "seen" => Seen(Math.Max(1, number)),
            _ => throw new CommandFailed("enemies near [how many], enemies calm 2, enemies hurt 25 (percent of health left), enemies clear or enemies seen 3"),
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

    private static IEnumerable<Step> Near(int most)
    {
        var enemies = Living().Take(most).ToList();
        if (enemies.Count == 0)
            throw new CommandFailed($"no living cannibal within {Around:0} m");
        var middle = Middle();
        foreach (var enemy in enemies)
        {
            Put(enemy, middle, new Vector2(11f, 16f));
            enemy.SetCurrentState(State.Combat, false);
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
        foreach (var enemy in calm)
        {
            enemy.InterruptCurrentAction(InterruptReason.Unknown);
            enemy.SetCurrentState(State.World, false);
            Put(enemy, Me + way.normalized * WaitingDistance, new Vector2(0f, 8f));
        }

        yield return Step.Wait(0.5f);
        ConsoleLog.Info($"{count} wait: {Describe(calm)}");
    }

    private static IEnumerable<Step> Hurt(int percent)
    {
        var enemy = Living().FirstOrDefault(a => a.GetHealth() > a.GetMaxHealth() * percent / 100f) ?? throw new CommandFailed("nobody with more health is here");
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
        if (!AiUtilities.RandomPointOnNavMeshRing(middle, ring, out var place, true))
            throw new CommandFailed($"no ground to stand on {ring.x:0} to {ring.y:0} m around {World.Format(middle)}");
        var look = Me - place;
        look.y = 0f;
        enemy.SetPositionAndRotation(place, look == Vector3.zero ? enemy.transform.rotation : Quaternion.LookRotation(look), true);
    }

    /// <summary>For a player: a place next to the partner, but not beside him.</summary>
    public static Vector3 Apart()
    {
        var partner = World.Partner().position;
        return AiUtilities.RandomPointOnNavMeshRing(partner, new Vector2(13f, 16f), out var place, true) ? place + Vector3.up * 0.5f : throw new CommandFailed("no ground to stand on around the partner");
    }

    private static string Describe(List<VailActor> enemies) => string.Join(", ", enemies.Where(a => a != null).Select(a =>
        FormattableString.Invariant($"{a.TypeId} {a.UniqueId} {Vector3.Distance(a.transform.position, Me):0} m, {a.GetState()?._name}, {a.GetHealth():0} health")));
}
