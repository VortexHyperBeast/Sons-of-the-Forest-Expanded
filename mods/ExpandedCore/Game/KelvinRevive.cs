using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using Sons.Multiplayer;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Kelvin helps a player up. The host leads him with the steps of <see cref="SlowAid"/>; at the end the same thing happens as when a player
/// holds the button. A player on the ground belongs to their own PC, so that one moves them while he pulls: <see cref="Follow"/>.
/// </summary>
internal static class KelvinRevive
{
    private const string PullName = "kelvin-pull";
    private const float Within = 60f;
    private const float WalksAgain = 2f;
    private const float SitsAgain = 4f;
    private const string SittingDown = "SitInPlace";
    private const float Behind = 1.1f;
    private const float SafeAt = 20f;
    private const float WalkSpeed = 4f;
    private const float PullSpeed = 1.3f;

    private static readonly SlowAid Aiding = new();
    private static string _patient; // Key of the player.
    private static float _restUntil, _orderedAt, _lookedAt;
    private static Vector3 _goal;
    private static Vector3? _safe;
    private static string _waits = "nobody is down";

    /// <summary>For tests alone: somebody who only exists here.</summary>
    private static Vector3? _pretended;

    // On the PC of the player who is pulled.
    private static float _heightAbove = float.NaN;

    public static bool Busy => Aiding.Step != Aid.None;
    public static Aid Step => Aiding.Step;

    public static void Reset()
    {
        Aiding.Forget();
        (_patient, _safe, _pretended, _waits) = (null, null, null, "nobody is down");
        _restUntil = _orderedAt = _lookedAt = 0f;
        _heightAbove = float.NaN;
    }

    /// <summary>The first use is slow.</summary>
    public static void Prepare() => _ = new RestNowStimuli().Cast<ImmediateStimuli>();

    /// <summary>The game has no animation of him helping, so he sits down next to them, the way he takes a break. Only while he helps.</summary>
    public static bool Sits(Thought thought) => Aiding.Step == Aid.Helps && thought?.GetSequence()?.name == SittingDown;

    private static (Group Group, Thought Thought)? Sitting(VailActor actor)
    {
        foreach (var (group, names) in VirginiaFight.GroupsOf(actor, State.World))
        {
            if (group._name == "Sit To Rest Now" && names.IndexOf(SittingDown) is var at and >= 0)
                return (group, group._thoughts[at]);
        }

        return null;
    }

    public static void Stop(string why)
    {
        if (!Busy)
            return;
        Kelvin.Note($"stops helping: {why}");
        Pull(null);
        Aiding.Forget();
        _patient = null;
    }

    /// <returns>True while he is busy with it.</returns>
    public static bool Update(VailActor actor, float now, float seconds)
    {
        var place = actor.transform.position;
        var person = Choose(place);
        var key = _pretended != null ? "pretended" : person?.Key;
        if (key != _patient)
        {
            if (Busy)
                StandUp(actor);
            Pull(null);
            Aiding.Forget();
            _patient = key;
        }

        if (key == null)
        {
            _waits = "nobody is down";
            return false;
        }

        var where = _pretended ?? person.Position;
        if (!Busy)
        {
            Aiding.Wait(seconds);
            var waits = WaitsFor(actor, where, now);
            if (waits != _waits && waits != null)
                Kelvin.Note($"does not go to help: {waits}");
            _waits = waits;
            if (waits != null)
                return false;
            Aiding.Begin();
            (_safe, _lookedAt, _orderedAt) = (null, now, 0f);
            Kelvin.Tell("Kelvin comes to help. He needs a while.");
        }

        var distance = Vector3.Distance(place, where);
        // Somebody may lie where nobody can walk.
        if (Aiding.Step == Aid.Walks && distance <= SlowAid.LosesReach && Creatures.EndsShort(actor) != null)
            distance = Math.Min(distance, SlowAid.Reach);
        var enemy = Kelvin.EnemyFrom(where);
        if (Aiding.Step == Aid.Walks && distance < SlowAid.Reach && _safe == null && enemy < SlowAid.PullsWithin)
            _safe = FindSafe(where);
        var before = Aiding.Step;
        var hurt = Kelvin.WasHurt(_lookedAt);
        _lookedAt = now;
        var arrived = _safe is { } to && Vector3.Distance(place, to) < 1.8f;
        var end = Aiding.Next(new AidLook(true, distance, enemy, hurt, _safe != null, arrived), seconds, KelvinRules.HelpSeconds(Kelvin.Book.Level(Skill.FirstAid)), Kelvin.Book.Courage);
        if (Aiding.Step != before)
        {
            Kelvin.Note(FormattableString.Invariant($"{before} to {Aiding.Step}, {distance:0.0} m, nearest enemy {enemy:0} m, done {Aiding.Progress * 100f:0} %"));
            _orderedAt = 0f;
            Pull(Aiding.Step == Aid.Drags ? key == "pretended" ? key : NetOf(person) : null);
            if (Aiding.Step == Aid.Drags)
                Kelvin.Count.Pulled++;
        }

        if (end == AidEnd.Broken)
        {
            Kelvin.Count.Broken++;
            _restUntil = now + SlowAid.Rest;
            Pull(null);
            StandUp(actor);
            return false;
        }

        if (end == AidEnd.Done)
        {
            Done(actor, person);
            return false;
        }

        if (_pretended != null && Aiding.Step == Aid.Drags)
            _pretended = actor.transform.position - actor.transform.forward * Behind;
        if (!Kelvin.Hindered(actor))
            Lead(actor, where, now);
        return true;
    }

    /// <summary>Why he does not begin, null when he can.</summary>
    private static string WaitsFor(VailActor actor, Vector3 patient, float now)
    {
        if (!Settings.KelvinRevives.Value)
            return "switched off";
        if (now < _restUntil)
            return "he rests after he was stopped";
        if (Kelvin.Hindrance(actor) is { } hindrance)
            return hindrance;
        if (actor.GetState()?._name is "Swimming" or "Drowning")
            return "he swims";
        return Kelvin.Book.Courage < KelvinRules.FightsFrom && Kelvin.EnemyFrom(patient) is var enemy and < SlowAid.TooClose ? FormattableString.Invariant($"an enemy is {enemy:0} m from the player and he is not brave enough") : null;
    }

    private static Kelvin.Person Choose(Vector3 place)
    {
        var down = Kelvin.People.Where(p => p.Dying && p.Location != null && Vector3.Distance(p.Position, place) < Within).ToList();
        foreach (var person in down)
            person.Position = person.Location.transform.position;
        // Nobody is left behind for somebody he likes more.
        return down.FirstOrDefault(p => p.Key == _patient) ?? (down.Count == 0 ? null : down.MinBy(p => KelvinRules.Prefers(Vector3.Distance(p.Position, place), Kelvin.Book.Likes(p.Key))));
    }

    private static void Lead(VailActor actor, Vector3 patient, float now)
    {
        switch (Aiding.Step)
        {
            case Aid.Walks:
                WalkTo(actor, patient, WalkSpeed, 1.2f, now);
                break;
            case Aid.Drags when _safe is { } safe:
                WalkTo(actor, safe, PullSpeed, 1f, now);
                break;
            case Aid.Helps when now - _orderedAt > SitsAgain && !Sits(actor._activeThought):
                var again = _orderedAt > 0f;
                _orderedAt = now;
                Orders.Told(actor, "kelvin", "sit down to help");
                actor.InterruptCurrentAction(InterruptReason.Unknown);
                if (!again)
                {
                    // Exactly what the game's order to take a break does, without touching the order he has.
                    actor.AddImmediateStimuli(new RestNowStimuli());
                    break;
                }

                // His mind did not choose it: then without asking his mind. Only an urgent group is not refused (read in PerformAction).
                Kelvin.Note($"did not sit down by himself, does {actor.GetActiveGroup()?._name}");
                if (Sitting(actor) is { } sit && !Creatures.Tell(actor, sit.Group, sit.Thought, new RestNowStimuli().Cast<IStimuli>(), "kelvin", "sit down to help"))
                    Kelvin.Note($"does not sit down, does {actor.GetActiveGroup()?._name}");
                break;
        }
    }

    private static void WalkTo(VailActor actor, Vector3 to, float speed, float stopAt, float now)
    {
        var walks = !Creatures.Stands(actor);
        if (_orderedAt > 0f && Vector3.Distance(_goal, to) < 1f && (walks || now - _orderedAt < WalksAgain))
            return;
        (_orderedAt, _goal) = (now, to);
        Creatures.Walk(actor, to, speed, stopAt, "kelvin");
    }

    private static void StandUp(VailActor actor)
    {
        if (Kelvin.Hindered(actor))
            return;
        Orders.Told(actor, "kelvin", "stand up");
        actor.InterruptCurrentAction(InterruptReason.Unknown);
    }

    /// <summary>Away from the enemies, better towards a player who stands, and only where one can walk.</summary>
    private static Vector3? FindSafe(Vector3 patient)
    {
        var middle = Vector3.zero;
        var enemies = Kelvin.Enemies.Where(e => Vector3.Distance(e.Place, patient) < SlowAid.PullsWithin * 1.5f).ToList();
        if (enemies.Count == 0)
            return null;
        middle = enemies.Aggregate(middle, (sum, e) => sum + e.Place) / enemies.Count;
        var away = patient - middle;
        away.y = 0f;
        if (away.magnitude < 0.5f)
            away = Vector3.forward;
        var here = Wild.AreaAt(patient);
        var friends = Kelvin.People.Where(p => !p.Dying).Select(p => p.Position).ToList();
        (Vector3 Place, float Score)? best = null;
        foreach (var angle in new[] { 0f, 40f, -40f, 80f, -80f })
        {
            if (Wild.Ground(patient + Quaternion.Euler(0f, angle, 0f) * away.normalized * SafeAt, 5f) is not { } place || Wild.AreaAt(place) != here || Mathf.Abs(place.y - patient.y) > 6f)
                continue;
            var score = enemies.Min(e => Vector3.Distance(e.Place, place)) - 0.3f * friends.Select(f => Vector3.Distance(f, place)).DefaultIfEmpty(0f).Min();
            if (best == null || score > best.Value.Score)
                best = (place, score);
        }

        return best?.Place;
    }

    private static void Done(VailActor actor, Kelvin.Person person)
    {
        StandUp(actor);
        Pull(null);
        Kelvin.Count.Aided++;
        _patient = null;
        if (_pretended != null)
        {
            _pretended = null;
            Kelvin.Note("helped the pretended player up");
            return;
        }

        if (person.Location.IsLocalPlayer)
        {
            LocalPlayer.Stats.HealedMp(false);
        }
        else
        {
            var entity = person.Location.GetComponentInParent<BoltEntity>();
            var help = entity == null ? null : entity.GetComponentInChildren<RevivePlayerInteraction>(true);
            if (help == null)
            {
                CoreLog.Fail("kelvin: this player cannot be helped up, the game's part for it was not found");
                return;
            }

            help.DoRevive();
        }

        Kelvin.Book.Like(person.Key, 3f);
        Kelvin.Book.Encourage(3f);
        Kelvin.Practise(Skill.FirstAid);
        Kelvin.Tell("Kelvin helped somebody up.");
    }

    // ---- being pulled, on every PC ----

    private static string NetOf(Kelvin.Person person)
    {
        var entity = person.Location.GetComponentInParent<BoltEntity>();
        return entity != null && entity.isAttached ? entity.networkId.PackedValue.ToString("x") : null;
    }

    private static void Pull(string net)
    {
        if ((Session.State.Get(PullName) ?? "") != (net ?? ""))
            Session.State.Set(PullName, net ?? "");
    }

    /// <summary>Every frame: if it is this player, they slide along behind him.</summary>
    public static void Follow()
    {
        var who = Session.State.Get(PullName);
        if (string.IsNullOrEmpty(who) || LocalPlayer.Entity is not { } me || me == null || !me.isAttached || me.networkId.PackedValue.ToString("x") != who || me.GetState<IPlayerState>().Dying != 1)
        {
            _heightAbove = float.NaN;
            return;
        }

        var him = Kelvin.Body != null ? Kelvin.Body : VailActorManager.FindActiveActor(VailActorTypeId.Robby);
        if (him == null)
            return;
        var body = LocalPlayer.Transform;
        var place = him.transform.position;
        // Something went wrong: better nothing than a jump across the island.
        if (Vector3.Distance(body.position, place) > 6f)
            return;
        if (float.IsNaN(_heightAbove))
            _heightAbove = Mathf.Clamp(body.position.y - place.y, -0.5f, 2f);
        var to = place - him.transform.forward * Behind;
        to.y = place.y + _heightAbove;
        body.position = Vector3.MoveTowards(body.position, to, 3f * Time.deltaTime);
        if (!LocalPlayer.Rigidbody.isKinematic)
            LocalPlayer.Rigidbody.velocity = Vector3.zero;
    }

    // ---- tests ----

    /// <summary>Alone nobody can be on the ground, so somebody is made up 12 m in front of him.</summary>
    public static string Pretend(bool byPlayer)
    {
        var actor = Kelvin.Body;
        var from = byPlayer ? LocalPlayer.Transform : actor.transform;
        if (Wild.Ground(from.position + from.forward * (byPlayer ? 4f : 12f), 6f) is not { } place)
            return "FAIL no ground for a pretended player here";
        Aiding.Forget();
        (_pretended, _patient, _restUntil) = (place, "pretended", 0f);
        return FormattableString.Invariant($"PASS somebody is pretended to lie {Vector3.Distance(place, actor.transform.position):0} m from him");
    }

    public static string TestSits() => $"{(Kelvin.Body is { } him && him != null && Sits(him._activeThought) ? "PASS" : "FAIL")} {Describe()}, does {Kelvin.Body?.GetActiveGroup()?._name}";

    public static string PretendOver()
    {
        _pretended = null;
        return "PASS nobody is pretended";
    }

    public static string Describe() => FormattableString.Invariant($"first aid {Aiding.Step} {Aiding.Progress * 100f:0} %{(Aiding.Step == Aid.Helps ? Kelvin.Body is { } sitting && sitting != null && Sits(sitting._activeThought) ? ", sits" : ", does not sit" : "")}{(!Busy && _waits != null ? $" ({_waits})" : "")}{(Kelvin.Body is { } body && body != null && (_pretended ?? Kelvin.People.FirstOrDefault(p => p.Key == _patient)?.Position) is { } at ? $", {Vector3.Distance(body.transform.position, at):0.0} m from the patient" : "")}");
}
