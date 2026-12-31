using Sons.Ai.Vail;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// The night siege, on the host: a tribe that hates the players storms their base in three waves. Half of each wave goes for the weakest wall, the
/// others for whoever is there. Called by <see cref="IslandEvents"/>; numbers: <see cref="EventRules"/>.
/// </summary>
internal static class EventSiege
{
    private const float BaseWithin = 25f, WallWithin = 30f;
    private const float AppearsNear = 55f, AppearsFar = 80f, GaveUp = 130f;
    private const float DriveEvery = 2.5f, StandsFor = 20f;

    private static float _away, _nextDrive;
    private static readonly Dictionary<int, (Vector3 Place, float At)> Seen = new();

    public static void Reset()
    {
        (_away, _nextDrive) = (0f, 0f);
        Seen.Clear();
        Scouts.StormEnds();
    }

    /// <returns>Null when it can begin, otherwise why not.</returns>
    public static string Begin(EventRun run, IReadOnlyList<Vector3> players, bool test)
    {
        if (!test && !EventRules.IsDusk(VailWorldSimulation.Instance().HourOfDay))
            return "it is not evening";
        run.Tribe = IslandEvents.Hater();
        if (run.Tribe < 0)
            return "no tribe hates the players";
        foreach (var player in players)
        {
            if (!test && !Homestead.IsNear(player, BaseWithin))
                continue;
            (run.X, run.Z, run.Left) = (player.x, player.z, EventRules.Prepares);
            return null;
        }

        return "nobody is at a base";
    }

    /// <summary>From where they come.</summary>
    public static void Horn(EventRun run)
    {
        var here = IslandEvents.CrateOf(run);
        var way = Tribes.Camps.Where(c => Tribes.TribeHere(c.Place) == run.Tribe).Select(c => c.Place - here).OrderBy(w => w.sqrMagnitude).FirstOrDefault();
        way.y = 0f;
        PeaceCall.Horn(here + (way.sqrMagnitude < 1f ? Vector3.forward : way.normalized) * 160f);
    }

    /// <summary>Those who live and have not run away.</summary>
    public static List<int> Standing(EventRun run, IReadOnlyList<Vector3> players)
    {
        var middle = IslandEvents.CrateOf(run);
        var world = VailWorldSimulation.Instance();
        return run.Enemies.Where(id =>
        {
            if (world.FindWorldActor(id) is not { } data || !data.IsLiving())
                return false;
            var body = VailActorManager.FindActiveActor(data);
            var place = body != null ? body.transform.position : data.Position();
            return Vector3.Distance(place, middle) < GaveUp || players.Any(p => Vector3.Distance(p, place) < 40f);
        }).ToList();
    }

    public static void Go(EventRun run, float now, float seconds, IReadOnlyList<Vector3> players)
    {
        var middle = IslandEvents.CrateOf(run);
        run.Left = Math.Max(0f, run.Left - seconds);
        run.Enemies = Standing(run, players);
        var there = players.Count(p => Vector3.Distance(p, middle) < EventRules.LeavesBase);
        _away = there > 0 ? 0f : _away + seconds;
        switch (EventRules.Siege(run.Waves, run.Left, run.Enemies.Count, _away))
        {
            case SiegeStep.Hurries:
                run.Left = EventRules.AfterBeaten;
                break;
            case SiegeStep.NextWave:
                NextWave(run, middle, there);
                break;
            case SiegeStep.Won:
                Tribes.Fears(run.Tribe);
                IslandEvents.End(run, HappeningEnd.Won, $"The siege is beaten! {IslandEvents.NameOf(run.Tribe)} fears you now.");
                return;
            case SiegeStep.Lost:
                IslandEvents.End(run, HappeningEnd.Lost, _away > 0f ? "You left your base to the attackers. They took what they wanted and went home." : "The attackers go home. They were not beaten.");
                return;
        }

        if (now < _nextDrive)
            return;
        _nextDrive = now + DriveEvery;
        foreach (var id in run.Enemies)
            Drive(id, middle, now);
    }

    private static void NextWave(EventRun run, Vector3 middle, int players)
    {
        var wave = run.Waves + 1;
        var before = run.Enemies.ToHashSet();
        var sent = IslandEvents.Send(run, middle, AppearsNear, AppearsFar, EventRules.Wave(wave, Math.Max(1, players), run.Enemies.Count), true, wave == EventRules.Waves);
        // No place for them: tried again a little later.
        if (sent == 0 && run.Enemies.Count < EventRules.MostAlive)
        {
            run.Left = 5f;
            return;
        }

        run.Waves = wave;
        run.Left = wave < EventRules.Waves ? EventRules.BetweenWaves : EventRules.LastWave;
        IslandEvents.Count.Waves++;
        if (Homestead.WeakestWall(middle, WallWithin) is { } wall)
            Scouts.Storm(run.Enemies.Where(id => !before.Contains(id)).Where((_, i) => i % 2 == 0), wall.Piece.transform.position);
        IslandEvents.Publish();
        IslandEvents.Everybody(EventView.SayName, wave switch { 1 => "They are coming!", 2 => "The second wave is coming!", _ => "The last wave is coming, with a big one!" });
    }

    /// <summary>He goes for whoever is near. Whoever has no body yet, or stands about somewhere, is told the way again.</summary>
    private static void Drive(int id, Vector3 middle, float now)
    {
        if (VailWorldSimulation.Instance().FindWorldActor(id) is not { } data)
            return;
        if (VailActorManager.FindActiveActor(data) is not { } body || body == null)
        {
            data.SetDestination(middle, false);
            return;
        }

        if (Creatures.Holds(body))
            return;
        PeaceCall.Drive(id);
        var place = body.transform.position;
        if (!Seen.TryGetValue(id, out var seen) || Vector3.Distance(seen.Place, place) > 3f || body.IsInCombatAwareState())
        {
            Seen[id] = (place, now);
            return;
        }

        if (now - seen.At < StandsFor || Vector3.Distance(place, middle) < 15f || Cannibals.Busy(body))
            return;
        Seen[id] = (place, now);
        Creatures.Walk(body, Wild.WayTo(place, middle), 5f, 3f, "events");
    }
}
