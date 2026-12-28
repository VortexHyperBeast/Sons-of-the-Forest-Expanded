using Sons.Ai.Vail;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Allies near a player fight whoever attacks a player, Kelvin, Virginia or one of them: a few at a time, those who are close already.
/// They do it with their own attacks. Called by <see cref="Peace"/> on the host, only while there is an ally tribe.
/// </summary>
internal static class PeaceHelp
{
    internal const float Fight = 45f; // From a player to the enemy.
    private const float Runs = 18f;
    private const float Reach = 3.2f, Leaves = 5f; // Metres where a blow lands, and where two are apart again.
    private const float Again = 2.5f;
    private const float NoHitFor = 2f;
    private const float Blow = 14f;
    private const float Calms = 6f;
    private const float Rests = 60f;
    private const float Remains = 8f; // Between two actions an enemy has nobody in mind, he is one all the same.

    /// <summary>Two who are at each other. It is not known whether their weapons hurt their own kind, so a blow without damage is made one.</summary>
    private sealed class Duel
    {
        public int Victim;
        public float Health;
        public float Since;
        public float Swung = float.MinValue;
    }

    private static readonly Dictionary<IntPtr, Duel> Duels = new();
    private static readonly Dictionary<IntPtr, float> Turned = new();
    /// <summary>Who went for one of ours, and when last.</summary>
    private static readonly Dictionary<int, float> Attackers = new();
    private static float _lastThreat;
    private static float _closest = float.MaxValue;

    public static void Reset()
    {
        Duels.Clear();
        Turned.Clear();
        Attackers.Clear();
        (_lastThreat, _closest) = (0f, float.MaxValue);
    }

    public static void Prepare() => _ = Threats(Tribes.PlayerPlaces).Count;

    private static List<(VailActor Actor, Vector3 Place)> Threats(IReadOnlyList<Vector3> players)
    {
        var found = new List<(VailActor, Vector3)>();
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || actor.ClassId is not (VailActorClassId.Cannibal or VailActorClassId.Creepy) || actor.IsDead() || !actor.IsInCombatAwareState() || Peace.IsCalm(actor) || Tribes.RunsHome(actor))
                continue;
            if (Peace.ClothOf(actor) != null)
                continue;
            var (id, now) = (actor.UniqueId, Time.realtimeSinceStartup);
            if (IsAfterUs(actor))
                Attackers[id] = now;
            else if (!Attackers.TryGetValue(id, out var last) || now - last > Remains)
                continue;
            var place = actor.transform.position;
            if (players.Any(p => Vector3.Distance(p, place) < Fight))
                found.Add((actor, place));
        }

        return found;
    }

    private static bool IsAfterUs(VailActor actor) =>
        actor._activeStimuli?.MonoStimuli is { } goal && goal != null
        && (Tribes.IsPlayer(goal.Pointer) || (goal.ParentActor is { } victim && victim != null && (victim.TypeId is VailActorTypeId.Robby or VailActorTypeId.Virginia || Peace.ClothOf(victim) != null)));

    /// <summary>For tests: how the helpers get on.</summary>
    public static string Describe() => (_closest < float.MaxValue ? FormattableString.Invariant($"closest in this fight {_closest:0.0} m, ") : "") + string.Join(", ", Peace.Allies.Where(a => a.Helps && a.Target != null).Select(a => FormattableString.Invariant(
        $"{a.Name} against {a.Target.TypeId} {a.Target.UniqueId}, {Vector3.Distance(a.Position, a.Target.transform.position):0.0} m, {(a.Actor._hasPath ? "walks" : a.Actor._waitingForPath ? "looks for a way" : "has no way")}, does {a.Actor._activeGroup?._name ?? "nothing"}, he is in {a.Target.GetState()?._name}")));

    public static void Update(float now)
    {
        var threats = Threats(Tribes.PlayerPlaces);
        if (threats.Count > 0 && now - _lastThreat > Calms)
            _closest = float.MaxValue;
        if (threats.Count == 0)
        {
            if (now - _lastThreat > Calms)
                Over();
            return;
        }

        _lastThreat = now;
        // They see the cloth of a player from further away.
        var reach = threats.Select(t => (t.Place, Within: AllyCloth.IsWornNear(t.Place, Fight) ? PeaceRules.HelpsClothWithin : PeaceRules.HelpsWithin)).ToList();
        var helpers = new List<(Peace.Kept Who, float Distance)>();
        foreach (var ally in Peace.Allies)
        {
            if (!Wild.HasBody(ally.Actor, ally.Id) || ally.Actor.IsDead() || !Peace.IsCalm(ally.Actor) || now < ally.RestUntil)
                continue;
            ally.Position = ally.Actor.transform.position;
            var near = reach.Where(t => Vector3.Distance(t.Place, ally.Position) < t.Within).ToList();
            if (near.Count == 0)
                continue;
            var distance = near.Min(t => Vector3.Distance(t.Place, ally.Position));
            helpers.Add((ally, distance - (ally.Helps ? 20f : 0f)));
        }

        var chosen = helpers.OrderBy(h => h.Distance).Take(PeaceRules.MostHelpers).Select(h => h.Who).ToList();
        foreach (var ally in Peace.Allies.Where(a => a.Helps && !chosen.Contains(a)))
            Stop(ally);
        foreach (var ally in chosen)
        {
            if (ally.Hurt)
            {
                Retreats(ally, threats, now);
                continue;
            }

            // He stays with his enemy, a new one goes where the fewest are.
            var same = threats.FirstOrDefault(t => ally.Target != null && t.Actor.Pointer == ally.Target.Pointer);
            var target = same.Actor != null && ally.Helps ? same : threats.MinBy(t => Vector3.Distance(t.Place, ally.Position) + 12f * chosen.Count(c => c != ally && c.Helps && c.Target != null && c.Target.Pointer == t.Actor.Pointer));
            Help(ally, target.Actor, Vector3.Distance(target.Place, ally.Position), now);
        }
    }

    private static void Help(Peace.Kept ally, VailActor enemy, float distance, float now)
    {
        if (!ally.Helps)
            Peace.Note($"{ally.Name} helps against {enemy.TypeId} {enemy.UniqueId}, {distance:0} m");
        (ally.Helps, ally.Target) = (true, enemy);
        _closest = Math.Min(_closest, distance);
        // Without anger they do not attack.
        if (ally.Anger is { } anger && anger._currentValue < 75f)
            anger._currentValue = 75f;
        if (ally.Fear is { } fear && fear._currentValue > 20f)
            fear._currentValue = 20f;
        Strikes(ally.Actor, enemy, distance, now, true);
        StrikesBack(enemy, ally.Actor, distance, now);
        if (now - ally.OrderedAt < Again || Cannibals.Busy(ally.Actor))
            return;
        if (distance > Runs)
        {
            ally.OrderedAt = now;
            // On a tree or a rock the enemy himself cannot be reached. Who is on his way there goes on.
            var goal = Wild.WayTo(ally.Position, enemy.transform.position);
            if (ally.Goal is not { } old || Vector3.Distance(old, goal) > 3f || !(ally.Actor._hasPath || ally.Actor._waitingForPath))
                Creatures.Walk(ally.Actor, goal, 6f, 3f, "peace");
            ally.Goal = goal;
            return;
        }

        ally.Goal = null;

        if (Attacks(ally.Actor, enemy) || enemy.ActorStimuli is not { } stimuli || stimuli == null)
            return;
        ally.OrderedAt = now;
        Peace.Count.HelpOrders++;
        if (Cannibals.GoFor(ally.Actor, stimuli, distance))
            Peace.Count.HelpTook++;
    }

    internal static bool Attacks(VailActor who, VailActor whom) =>
        Cannibals.MoveOf(who, who._activeThought) is Move.Attack or Move.Charge && who._activeStimuli?.MonoStimuli is { } goal && goal != null && goal.ParentActor is { } victim && victim != null && victim.Pointer == whom.Pointer;

    /// <summary>Whoever is attacked from close turns around now and then, which takes him off the players.</summary>
    private static void StrikesBack(VailActor enemy, VailActor ally, float distance, float now)
    {
        if (enemy.ClassId != VailActorClassId.Cannibal || distance > 6f)
            return;
        Strikes(enemy, ally, distance, now, false);
        if (Turned.TryGetValue(enemy.Pointer, out var next) && now < next)
            return;
        Turned[enemy.Pointer] = now + 4f;
        if (UnityEngine.Random.value < 0.5f && ally.ActorStimuli is { } stimuli && stimuli != null)
            Cannibals.GoFor(enemy, stimuli, distance);
    }

    private static void Strikes(VailActor who, VailActor whom, float distance, float now, bool ours)
    {
        if (distance > Leaves)
        {
            Duels.Remove(who.Pointer);
            return;
        }

        var (id, health) = (whom.UniqueId, whom.GetHealth());
        if (!Duels.TryGetValue(who.Pointer, out var duel) || duel.Victim != id)
            Duels[who.Pointer] = duel = new Duel { Victim = id, Health = health, Since = now };
        // One swing is shorter than the time between two blows, so it is remembered.
        if (distance <= Reach && Attacks(who, whom))
            duel.Swung = now;
        if (health < duel.Health - 0.5f)
        {
            if (ours && now - duel.Swung < 2f)
                Peace.Count.HelpHits++;
            (duel.Health, duel.Since) = (health, now);
            return;
        }

        if (distance > Reach || now - duel.Since < NoHitFor || duel.Swung <= duel.Since)
            return;
        whom.DamageActor(Blow, false);
        (duel.Health, duel.Since) = (whom.GetHealth(), now);
        if (ours)
            Peace.Count.HelpHits++;
    }

    private static void Retreats(Peace.Kept ally, List<(VailActor Actor, Vector3 Place)> threats, float now)
    {
        var from = threats.MinBy(t => Vector3.Distance(t.Place, ally.Position)).Actor.ActorStimuli;
        Stop(ally);
        ally.RestUntil = now + Rests;
        if (from != null && Cannibals.RunAway(ally.Actor, from))
            Peace.Note($"{ally.Name} is hurt and retreats");
    }

    private static void Stop(Peace.Kept ally)
    {
        ally.Helps = false;
        ally.Target = null;
        ally.Goal = null;
    }

    private static void Over()
    {
        Duels.Clear();
        Turned.Clear();
        Attackers.Clear();
        foreach (var ally in Peace.Allies.Where(a => a.Helps).ToList())
        {
            Stop(ally);
            if (!Wild.HasBody(ally.Actor, ally.Id) || ally.Actor.IsDead() || Cannibals.Busy(ally.Actor))
                continue;
            if (ally.Anger is { } anger)
                anger._currentValue = 10f;
            ally.Actor.InterruptCurrentAction(InterruptReason.LostStimuli);
            ally.Actor.SetCurrentState(State.World, false);
            Peace.Note($"{ally.Name} is done fighting");
        }
    }
}
