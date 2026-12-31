using Endnight.Utilities;
using Sons.Ai.Vail;
using Sons.Animation.Mae;
using Sons.Characters;
using Sons.StatSystem;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Brown bears: a few on the island, each around its own home. A bear warns whoever comes close, then attacks. Small cannibals run from it,
/// big ones and groups may fight it, and sometimes it hunts them. In winter they are asleep and gone.
/// A bear is the game's moose with another body (<see cref="BearBody"/>) and another mind: the host decides with <see cref="BearRules"/>
/// what it does and tells everybody, and a blow of the paw is felt on the PC of the player who stands in front of it.
/// </summary>
internal sealed class Bears : IFeature
{
    private const string Us = "bears";
    private const string DataName = "bears";
    private const string NewsName = "bears";
    private const float WorldEvery = 1.5f;
    private const float ThinkEvery = 0.2f;
    private const float CannibalsEvery = 1.2f;
    private const float FindsEvery = 0.5f;
    private const float IslandReach = 1750f;
    private const float Runs = 8f;
    private const float Walks = 1.6f;
    private const float ChargeRest = 14f;
    private const float ChargeSeconds = 5f;
    private const float TurnsPerSecond = 200f;
    private const float CallHomeEvery = 60f;
    private const float FleeAgain = 6f;
    private const float BiteOfCannibal = 14f;

    /// <summary>What a moose does and a bear does not.</summary>
    private static readonly HashSet<string> OnlyMoose = new() { "Kick Player", "Moose Alerted", "Moose Flee From Enemies", "Flee from Loud Noise", "Back Away", "Find Friends", "Charge Player" };

    public static readonly Type[] GameTypes = BearBody.GameTypes.Concat(new[] { typeof(WorldSimActor), typeof(MonoBehaviourStimuli), typeof(PlayerLocation), typeof(Stat), typeof(Group), typeof(Thought), typeof(PlayerStats) }).ToArray();

    private sealed class Bear
    {
        public BearRecord Record;
        public VailActor Actor;
        public int Id;
        public string Net;
        public float Temper;
        public BearMood Mood;
        public float MoodAt;
        public float Health;
        public float ContactAt;
        public float HurtAt = float.NegativeInfinity;
        public float FeltAt = float.NegativeInfinity;
        public VailActor Prey;
        public int PreyId;
        public BearAct Act;
        public int Number;
        public float ActAt = float.NegativeInfinity;
        public float NextSwipe;
        public float NextCharge;
        public float ChargesUntil;
        public float ToldAt;
        public Transform Chases;
        public Vector3? Faces;
        public float OldScale;
        public float OldHealth;
        public bool Dead;
    }

    /// <summary>A paw on its way down.</summary>
    private sealed record Blow(VailActor Actor, int Id, float At);

    /// <summary>For tests.</summary>
    private sealed class Counts
    {
        public int Roars, Swipes, Charges, HitPlayer, HitCannibal, Fled, Fought, Hunts;
        public override string ToString() => $"roars {Roars}, blows {Swipes}, charges {Charges}, hit me {HitPlayer}, hit cannibals {HitCannibal}, cannibals fled {Fled} and fought {Fought}, hunts {Hunts}";
    }

    private static List<BearRecord> _records;
    private static WorldData _readFrom;
    private static readonly List<Bear> Here = new();
    private static bool _homesTurn;
    private static readonly List<Blow> Blows = new();
    private static readonly Dictionary<string, int> Seen = new(); // Guests: the last number of each bear.
    private static readonly Dictionary<int, float> Told = new(); // Cannibals.
    private static readonly Dictionary<IntPtr, (Group Group, Thought Thought)> Charge = new();
    private static readonly List<Vector3> Villages = new();
    private static List<BearNews> _news = new();
    private static string _newsText;
    private static Counts _count = new();
    private static string _last = "nothing yet";
    private static float _nextCall;
    private float _nextWorld, _nextThink, _nextCannibals, _nextFind;
    private bool _wasOn;

    public string Name => Us;
    float IFeature.Rest => Here.Count > 0 ? 0f : 0.1f;
    public string Doing { get; private set; } = "";
    private static bool InGame => Session.Ready && PlayerView.IsThere;
    private static bool Decides => InGame && !BoltNetwork.isClient && Creatures.Patched && Settings.Bears.Value;

    public Bears() => Creatures.Moved += AfterMoves;

    public bool Prepare()
    {
        Doing = "loads the bear";
        if (!InGame || !BearBody.Load())
            return false;
        if (!BoltNetwork.isClient)
            Read();
        return true;
    }

    public void Reset()
    {
        BearShow.End();
        // The bodies are thrown away with the world.
        BearBody.Reset(false);
        Forget();
        _records = null;
        _readFrom = null;
        _count = new Counts();
        _last = "nothing yet";
        _nextCall = _nextWorld = _nextThink = _nextCannibals = _nextFind = 0f;
        _wasOn = false;
    }

    private static void Forget()
    {
        Here.Clear();
        Blows.Clear();
        Seen.Clear();
        Told.Clear();
        Charge.Clear();
        Villages.Clear();
        _news = new List<BearNews>();
        _newsText = null;
    }

    public void Update(float now)
    {
        if (!InGame || Time.timeScale == 0f)
            return;
        if (BoltNetwork.isClient)
        {
            if (now >= _nextFind)
            {
                _nextFind = now + FindsEvery;
                Doing = "finds bears";
                Listen(now);
            }

            return;
        }

        if (!Decides)
        {
            if (_wasOn)
                SwitchedOff();
            _wasOn = false;
            return;
        }

        _wasOn = true;
        if (_records == null || Worlds.Data != _readFrom)
            Read();
        if (now >= _nextWorld)
        {
            _nextWorld = now + WorldEvery;
            Doing = "the bears of the island";
            Island(now);
        }
        else if (Here.Count > 0 && now >= _nextThink)
        {
            _nextThink = now + ThinkEvery;
            Doing = "what a bear does";
            foreach (var bear in Here)
                Think(bear, now);
            Publish();
        }
        else if (Here.Count > 0 && now >= _nextCannibals)
        {
            _nextCannibals = now + CannibalsEvery;
            Doing = "cannibals near a bear";
            Cannibal(now);
        }
    }

    // ---- the island (host) ----

    private static void Read()
    {
        foreach (var bear in Here)
            LetGo(bear);
        Forget();
        _readFrom = Worlds.Data;
        _records = BearRecord.Load(Worlds.Data.Parts.GetValueOrDefault(DataName));
        foreach (var zone in VailWorldSimulation.Instance()._vailZoneBases)
        {
            var village = zone == null ? null : zone.TryCast<CannibalVillage>();
            if (village != null)
                Villages.Add(village.GetCenterPosition());
        }

        CoreLog.Info($"bears: {_records.Count} homes in this world");
    }

    private static void Write() => Worlds.Data.Parts[DataName] = BearRecord.Save(_records);

    private static void Island(float now)
    {
        var world = VailWorldSimulation.Instance();
        var winter = world.CurrentSeason.ToString() == "Winter";
        var hours = world.TimeInHours;
        var players = Wild.PlayersOutside();
        for (var i = Here.Count - 1; i >= 0; i--)
        {
            var bear = Here[i];
            if (Wild.HasBody(bear.Actor, bear.Id))
            {
                if (!bear.Dead)
                    bear.Record.Health = Part(bear);
                if (!bear.Dead && bear.Actor.IsDead())
                    Dies(bear, hours);
                continue;
            }

            LetGo(bear);
            Here.RemoveAt(i);
            Publish();
        }

        if (!world.ShouldSpawnEnemies && _records.All(r => r.Id == 0))
            return;
        // One new home at each look: finding ground costs time.
        // And not together with the search for a place to stand, but by turns, because there may be no home to be found.
        _homesTurn = !_homesTurn && _records.Count < BearRules.Most;
        if (_homesTurn)
        {
            FindHome(players);
            return;
        }

        var searched = false;
        foreach (var record in _records)
        {
            var home = new Vector3(record.X, 0f, record.Z);
            var data = record.Id == 0 ? null : world.FindWorldActor(record.Id);
            if (data == null)
            {
                if (record.Id != 0 && Here.All(b => b.Record != record))
                {
                    // Dead for long, or the game took it away.
                    record.Id = 0;
                    Write();
                }

                if (record.Id != 0 || winter || !world.ShouldSpawnEnemies || hours < record.BackAt || players.Any(p => Flat(p, home) < BearRules.FromPlayers) || searched || now < record.LookAgain)
                    continue;
                searched = true;
                if (Wild.Ground(home, 15f) is not { } place)
                {
                    record.LookAgain = now + 10f;
                    continue;
                }


                data = Wild.Spawn(VailActorTypeId.Moose, place);
                if (data == null)
                    return;
                if (record.BackAt > 0f)
                    record.Health = 1f;
                (record.Id, record.BackAt) = (data.UniqueId, 0f);
                Write();
                CoreLog.Info(FormattableString.Invariant($"bears: {record.Id} lives at {place.x:0} {place.z:0} now"));
                return;
            }

            if (Here.Any(b => b.Id == record.Id))
                continue;
            var actor = VailActorManager.FindActiveActor(data);
            if (actor != null)
            {
                if (Appears(record, actor, now))
                    return; // One new body at each look.
                continue;
            }

            if (data.IsDead())
            {
                if (record.BackAt <= 0f)
                {
                    record.BackAt = hours + BearRules.ReplacedAfterHours;
                    Write();
                }

                continue;
            }

            if ((winter || !world.ShouldSpawnEnemies) && players.All(p => Flat(p, data.Position()) > BearRules.FromPlayers))
            {
                world.RemoveActor(data);
                record.Id = 0;
                Write();
                continue;
            }

            if (now >= _nextCall && Flat(data.Position(), home) > BearRules.Range)
            {
                _nextCall = now + CallHomeEvery / BearRules.Most;
                data.SetDestination(home, false);
            }
        }
    }

    private static void FindHome(List<Vector3> players)
    {
        var spot = new Vector3(UnityEngine.Random.Range(-IslandReach, IslandReach), 0f, UnityEngine.Random.Range(-IslandReach, IslandReach));
        if (Villages.Any(v => Flat(v, spot) < BearRules.FromVillages) || _records.Any(r => Flat(new Vector3(r.X, 0f, r.Z), spot) < BearRules.FromBears) || players.Any(p => Flat(p, spot) < BearRules.FromPlayers))
            return;
        if (Wild.Ground(spot, 12f) is not { } place)
            return;
        _records.Add(new BearRecord { X = place.x, Z = place.z });
        Write();
    }

    private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

    private static bool Appears(BearRecord record, VailActor actor, float now)
    {
        if (!BearBody.PutOn(actor, _records.IndexOf(record)))
            return false;
        var bear = new Bear { Record = record, Actor = actor, Id = record.Id, Net = Wild.NetOf(actor), Temper = BearRules.Temper(record.Id), MoodAt = now, ContactAt = now, OldScale = actor.GetScaleMult(), Dead = actor.IsDead() };
        actor.SetScaleMult(BearRules.Scale);
        if (Wild.StatOf(actor, "HealthStat") is { } health)
        {
            bear.OldHealth = health._max;
            health.SetMax(BearRules.FullHealth);
            if (!bear.Dead)
                health.SetCurrentValue(BearRules.FullHealth * Mathf.Clamp(record.Health, 0.05f, 1f));
        }

        bear.Health = actor.GetHealth();
        Here.Add(bear);
        if (!bear.Dead)
            Creatures.Hold(actor, (_, group, _) => May(bear, group));
        Note(bear, FormattableString.Invariant($"is near, temper {bear.Temper:0.00}, health {bear.Health:0}"));
        Publish();
        return true;
    }

    /// <summary>The game uses bodies again: what was changed must be gone.</summary>
    private static void LetGo(Bear bear)
    {
        if (bear.Actor == null)
            return;
        Creatures.Free(bear.Actor.Pointer);
        BearBody.TakeOff(bear.Actor);
        if (Mathf.Approximately(bear.Actor.GetScaleMult(), BearRules.Scale) && bear.OldScale > 0f)
            bear.Actor.SetScaleMult(bear.OldScale);
        if (bear.OldHealth > 0f && Wild.StatOf(bear.Actor, "HealthStat") is { } health && Mathf.Approximately(health._max, BearRules.FullHealth))
            health.SetMax(bear.OldHealth);
    }

    private static void Dies(Bear bear, float hours)
    {
        (bear.Dead, bear.Faces) = (true, null);
        bear.Record.BackAt = hours + BearRules.ReplacedAfterHours;
        Write();
        Creatures.Free(bear.Actor.Pointer);
        Note(bear, "is dead");
    }

    /// <summary>They stay in the world as what the game knows: moose. Switched on again they are bears again.</summary>
    private static void SwitchedOff()
    {
        foreach (var bear in Here)
            LetGo(bear);
        Here.Clear();
        Blows.Clear();
        Publish();
    }

    private static float Part(Bear bear) => Mathf.Clamp01(bear.Actor.GetHealth() / BearRules.FullHealth);

    // ---- one bear (host) ----

    /// <summary>Asked before the game's own mind of a moose begins something.</summary>
    private static bool May(Bear bear, Group group)
    {
        var name = group._name ?? "";
        if (BearShow.Has(bear.Id) && !Creatures.IsUrgent(group))
        {
            Rest(bear.Actor, group, 2f);
            return false;
        }

        if (!OnlyMoose.Contains(name))
        {
            if (Creatures.IsUrgent(group) || bear.Mood == BearMood.Calm || name.Contains("Fire") || name.Contains("Burn"))
                return true;
            Rest(bear.Actor, group, 2f);
            return false;
        }

        // Otherwise it is asked again at once.
        Rest(bear.Actor, group, 30f);
        return false;
    }

    private static void Rest(VailActor actor, Group group, float seconds)
    {
        var rests = actor._cooldowns;
        if (rests != null)
            rests[group] = Time.time + seconds;
    }

    private static void Think(Bear bear, float now)
    {
        if (bear.Dead || !Wild.HasBody(bear.Actor, bear.Id) || bear.Actor.IsDead())
            return;
        var actor = bear.Actor;
        var place = actor.transform.position;
        var health = actor.GetHealth();
        var hurt = health < bear.Health - 0.5f;
        bear.Health = health;
        if (hurt)
            (bear.HurtAt, bear.ContactAt) = (now, now);
        if (BearShow.Has(bear.Id))
        {
            (bear.Mood, bear.MoodAt, bear.Prey, bear.ChargesUntil) = (BearMood.Calm, now, null, 0f);
            bear.Faces = BearShow.Leads(actor, now, Walks, Runs);
            return;
        }

        if (bear.Prey != null && (!Wild.HasBody(bear.Prey, bear.PreyId) || bear.Prey.IsDead() || Vector3.Distance(bear.Prey.transform.position, place) > 60f))
            bear.Prey = null;

        PlayerLocation player = null;
        var toPlayer = float.MaxValue;
        foreach (var one in PlayerLocation._players)
        {
            // Who lies on the ground is no danger any more.
            if (one == null || !one.IsActive || one.AreaMask != 0 || Virginia.IsDying(one.gameObject))
                continue;
            var far = Vector3.Distance(one.transform.position, place);
            if (far < toPlayer)
                (player, toPlayer) = (one, far);
        }

        var sleeps = actor.GetState()?._name == "Sleeping";
        var toPrey = bear.Prey == null ? float.MaxValue : Vector3.Distance(bear.Prey.transform.position, place);
        var nearest = Math.Min(toPlayer, toPrey);
        var home = new Vector3(bear.Record.X, 0f, bear.Record.Z);
        var fromHome = Flat(place, home);
        // Asleep it only notices who is very close.
        var mood = sleeps && !hurt && nearest > 6f ? BearMood.Calm : BearRules.Next(bear.Mood, bear.Temper, new BearSees(nearest, hurt, fromHome, now - bear.MoodAt, now - bear.ContactAt, health / BearRules.FullHealth));
        if (mood != bear.Mood)
            Turns(bear, mood, nearest, sleeps, now);
        else if (hurt && now - bear.ActAt > 1f)
            Acts(bear, BearAct.Flinches, now);

        switch (bear.Mood)
        {
            case BearMood.Calm:
                bear.Faces = null;
                if (!sleeps && fromHome > BearRules.Range && now - bear.ToldAt > 20f && now - bear.MoodAt > 5f)
                {
                    bear.ToldAt = now;
                    Creatures.Walk(actor, OnGround(home), Walks, 15f, Us);
                }

                break;
            case BearMood.Warns:
                bear.Faces = player == null ? null : player.transform.position;
                break;
            case BearMood.GoesHome:
                bear.Faces = null;
                if (now - bear.ToldAt > 5f)
                {
                    bear.ToldAt = now;
                    Creatures.Walk(actor, OnGround(home), now - bear.HurtAt < 15f ? Runs : Walks, 10f, Us);
                }

                break;
            case BearMood.Attacks:
                if (toPrey < toPlayer)
                    Attack(bear, bear.Prey.transform, toPrey, null, now);
                else if (player != null)
                    Attack(bear, player.transform, toPlayer, player, now);
                break;
        }
    }

    private static Vector3 OnGround(Vector3 place) => Wild.Ground(place, 15f) ?? place;

    private static void Turns(Bear bear, BearMood mood, float nearest, bool slept, float now)
    {
        Note(bear, FormattableString.Invariant($"{bear.Mood} -> {mood}, nearest {(nearest > 9999f ? -1f : nearest):0} m, health {bear.Health:0}"));
        (bear.Mood, bear.MoodAt) = (mood, now);
        bear.ChargesUntil = 0f;
        bear.Chases = null;
        bear.ToldAt = float.NegativeInfinity;
        if (slept)
            bear.Actor.SetCurrentState(State.World, false);
        switch (mood)
        {
            case BearMood.Warns:
                bear.Actor.InterruptCurrentAction(InterruptReason.Unknown);
                Acts(bear, BearAct.Roars, now);
                _count.Roars++;
                break;
            case BearMood.Attacks:
                bear.ContactAt = now;
                bear.NextSwipe = Math.Max(bear.NextSwipe, now + 0.3f);
                Acts(bear, BearAct.Growls, now);
                break;
            case BearMood.GoesHome:
                bear.Prey = null;
                break;
        }
    }

    private static void Attack(Bear bear, Transform target, float distance, PlayerLocation player, float now)
    {
        var actor = bear.Actor;
        var swings = now - bear.ActAt < BearRules.SwipeSeconds && bear.Act == BearAct.Swipes;
        bear.Faces = distance < BearRules.SwipeReach * 1.4f ? target.position : null;
        if (swings)
            return;
        if (distance < BearRules.SwipeReach * 0.85f)
        {
            bear.ContactAt = now;
            bear.ChargesUntil = 0f;
            if (now < bear.NextSwipe)
                return;
            bear.NextSwipe = now + BearRules.SwipeEvery;
            bear.Chases = null;
            actor.InterruptCurrentAction(InterruptReason.Unknown);
            Acts(bear, BearAct.Swipes, now);
            _count.Swipes++;
            return;
        }

        if (now < bear.ChargesUntil)
            return;
        if (player != null && distance > BearRules.ChargeFrom && distance < 30f && now >= bear.NextCharge && Charges(bear, player, now))
            return;
        // The path follows whoever runs away. Told again in case the game ended it.
        if (bear.Chases != null && bear.Chases.Pointer == target.Pointer && now - bear.ToldAt < 2.5f && (actor._hasMoveToTarget || !Creatures.Stands(actor) || now - bear.ToldAt < 0.6f))
            return;
        (bear.Chases, bear.ToldAt) = (target, now);
        Creatures.Follow(actor, target, Runs, BearRules.SwipeReach * 0.6f, Us);
    }

    /// <summary>The game's own charge of a moose, which knocks a player over.</summary>
    private static bool Charges(Bear bear, PlayerLocation player, float now)
    {
        bear.NextCharge = now + ChargeRest;
        if (ChargeOf(bear.Actor) is not { Group: not null } charge)
            return false;
        var stimuli = player.GetComponentInChildren<Sons.Ai.Vail.StimuliTypes.PlayerStimuli>(true);
        if (stimuli == null)
            stimuli = player.transform.root.GetComponentInChildren<Sons.Ai.Vail.StimuliTypes.PlayerStimuli>(true);
        if (stimuli == null || !Creatures.Tell(bear.Actor, charge.Group, charge.Thought, stimuli.Cast<IStimuli>(), Us, "charge"))
            return false;
        bear.Chases = null;
        bear.ChargesUntil = now + ChargeSeconds;
        _count.Charges++;
        Note(bear, "charges");
        return true;
    }

    private static (Group Group, Thought Thought) ChargeOf(VailActor actor)
    {
        var controller = actor._controller;
        if (controller == null)
            return default;
        if (Charge.TryGetValue(controller.Pointer, out var known))
            return known;
        (Group, Thought) found = default;
        if (controller.HasStateSet(State.World))
        {
            foreach (var item in controller.GetStateSet(State.World)._groupsList)
            {
                var group = item?._group;
                if (group != null && group._name == "Charge Player" && group._thoughts != null && group._thoughts.Count > 0)
                    found = (group, group._thoughts[0]);
            }
        }

        return Charge[controller.Pointer] = found;
    }

    private static void Acts(Bear bear, BearAct act, float now)
    {
        (bear.Act, bear.ActAt) = (act, now);
        bear.Number++;
        Shows(bear.Actor, act, bear.Number, now);
        Publish();
    }

    // ---- cannibals and bears (host) ----

    private static void Cannibal(float now)
    {
        foreach (var old in Told.Where(t => now > t.Value).Select(t => t.Key).ToList())
            Told.Remove(old);
        var bears = Here.Where(b => !b.Dead && Wild.HasBody(b.Actor, b.Id)).ToList();
        if (bears.Count == 0)
            return;
        var cannibals = new List<(VailActor Actor, Vector3 Place)>();
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor != null && actor.ClassId == VailActorClassId.Cannibal && !actor.IsDead() && (int)actor.AreaMask == 0)
                cannibals.Add((actor, actor.transform.position));
        }

        foreach (var bear in bears)
        {
            var place = bear.Actor.transform.position;
            var near = cannibals.Where(c => Vector3.Distance(c.Place, place) < BearRules.ScaresWithin).OrderBy(c => Vector3.Distance(c.Place, place)).ToList();
            if (near.Count == 0)
                continue;
            if (bear.Mood == BearMood.Calm && !Told.ContainsKey(near[0].Actor.UniqueId))
            {
                // It met somebody new: sometimes it wants him.
                if (UnityEngine.Random.value < BearRules.Hunts(bear.Temper))
                    Hunt(bear, near[0].Actor, now);
            }

            foreach (var (actor, at) in near)
            {
                var id = actor.UniqueId;
                var distance = Vector3.Distance(at, place);
                var fights = actor._activeStimuli?.MonoStimuli is { } goal && goal != null && goal.ParentActor is { } victim && victim != null && victim.Pointer == bear.Actor.Pointer;
                if (fights && distance < 3.5f && now - bear.HurtAt > 2.5f && now - bear.FeltAt > 2.5f)
                {
                    // The weapons of cannibals may go through animals.
                    bear.FeltAt = now;
                    bear.Actor.DamageActor(BiteOfCannibal, false);
                    if (bear.Prey == null)
                        Hunt(bear, actor, now);
                }

                if (Told.ContainsKey(id) || Creatures.Holds(actor) || Tribes.RunsHome(actor))
                    continue;
                var stimuli = bear.Actor.ActorStimuli;
                if (stimuli == null)
                    continue;
                var big = actor.TypeId is VailActorTypeId.FatMale or VailActorTypeId.FatFemale or VailActorTypeId.FacelessMale;
                var friends = near.Count(n => n.Actor.Pointer != actor.Pointer);
                if (UnityEngine.Random.value < BearRules.Dare(big, friends))
                {
                    if (!Cannibals.GoFor(actor, stimuli, distance))
                        continue;
                    _count.Fought++;
                    Told[id] = now + 4f;
                    Note(bear, $"is attacked by {actor.TypeId} {id}");
                    continue;
                }

                if (Wild.StatOf(actor, "FearStat") is { } fear && fear._currentValue < 97f)
                    fear.SetCurrentValue(97f);
                if (!Cannibals.RunAway(actor, stimuli))
                    continue;
                _count.Fled++;
                Told[id] = now + FleeAgain;
                Note(bear, $"scares {actor.TypeId} {id} away");
            }
        }
    }

    private static void Hunt(Bear bear, VailActor prey, float now)
    {
        (bear.Prey, bear.PreyId) = (prey, prey.UniqueId);
        _count.Hunts++;
        if (bear.Mood != BearMood.Attacks)
            Turns(bear, BearMood.Attacks, Vector3.Distance(prey.transform.position, bear.Actor.transform.position), bear.Actor.GetState()?._name == "Sleeping", now);
        Note(bear, $"goes for {prey.TypeId} {prey.UniqueId}");
    }

    // ---- on every PC ----

    private static void Publish()
    {
        if (!BoltNetwork.isRunning)
            return;
        // A body gets its network number a moment after it appears. Without it a guest would see a moose for ever.
        foreach (var bear in Here.Where(b => b.Net == "" && b.Actor != null))
            bear.Net = Wild.NetOf(bear.Actor);
        var text = BearNews.Pack(Here.Where(b => b.Net != "").Select(b => new BearNews(b.Net, b.Act, b.Number, Math.Max(0, _records.IndexOf(b.Record)))));
        if (Session.State.Get(NewsName) != text)
            Session.State.Set(NewsName, text);
    }

    /// <summary>Guests: which of the moose near them are bears.</summary>
    private static void Listen(float now)
    {
        if (BearBody.Count == 0 && _news.Count == 0)
            return;
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || actor.TypeId != VailActorTypeId.Moose)
                continue;
            var net = Wild.NetOf(actor);
            var known = net != "" && _news.Any(n => n.Net == net);
            if (known && !BearBody.IsWorn(actor))
                BearBody.PutOn(actor, _news.First(n => n.Net == net).Look);
            else if (!known && BearBody.IsWorn(actor))
                BearBody.TakeOff(actor);
        }
    }

    /// <summary>Guests: every frame, so that nobody is hit before the paw comes down.</summary>
    private static void News(float now)
    {
        var text = Session.State.Get(NewsName);
        if (text == _newsText)
            return;
        _newsText = text;
        _news = BearNews.Unpack(text);
        foreach (var news in _news)
        {
            var first = !Seen.TryGetValue(news.Net, out var last);
            Seen[news.Net] = news.Number;
            // What it did before I came is over.
            if (first || last == news.Number || news.Act == BearAct.None)
                continue;
            foreach (var actor in VailActorManager.GetActiveActors())
            {
                if (actor == null || actor.TypeId != VailActorTypeId.Moose || Wild.NetOf(actor) != news.Net)
                    continue;
                Shows(actor, news.Act, news.Number, now);
                break;
            }
        }
    }

    private static void Shows(VailActor actor, BearAct act, int number, float now)
    {
        BearBody.Do(actor, act, number, now);
        if (act == BearAct.Swipes)
            Blows.Add(new Blow(actor, actor.UniqueId, now + BearRules.SwipeHits));
    }

    /// <summary>After the animations of this frame.</summary>
    private static void AfterMoves()
    {
        // In every frame, so first what costs nothing. Only guests hear news.
        if (Here.Count == 0 && Blows.Count == 0 && !BearBody.Any && !BoltNetwork.isClient)
            return;
        if (!InGame || Time.timeScale == 0f)
            return;
        var now = Time.realtimeSinceStartup;
        if (BoltNetwork.isClient)
            News(now);
        foreach (var bear in Here)
            Face(bear);
        BearBody.Pose(now);
        for (var i = Blows.Count - 1; i >= 0; i--)
        {
            var blow = Blows[i];
            if (now < blow.At)
                continue;
            Blows.RemoveAt(i);
            if (Wild.HasBody(blow.Actor, blow.Id) && !blow.Actor.IsDead())
                Lands(blow);
        }
    }

    private static void Face(Bear bear)
    {
        if (bear.Faces is not { } goal || bear.Dead || !Wild.HasBody(bear.Actor, bear.Id))
            return;
        var place = bear.Actor.transform;
        var way = goal - place.position;
        way.y = 0f;
        if (way.sqrMagnitude < 0.04f || Vector3.Angle(place.forward, way) < 4f)
            return;
        var turned = Quaternion.RotateTowards(place.rotation, Quaternion.LookRotation(way), TurnsPerSecond * Math.Min(Time.deltaTime, 0.1f));
        bear.Actor.SetPositionAndRotation(place.position, turned, true);
    }

    private static bool InFront(Transform bear, Vector3 at, float reach)
    {
        var way = at - bear.position;
        if (Math.Abs(way.y) > 2.5f)
            return false;
        way.y = 0f;
        return way.magnitude < reach && (way.magnitude < 1f || Vector3.Angle(bear.forward, way) < 75f);
    }

    private static void Lands(Blow blow)
    {
        var bear = blow.Actor.transform;
        // Each PC knows best where its own player is.
        var me = LocalPlayer.Transform;
        if (me != null && InFront(bear, me.position, BearRules.SwipeReach) && LocalPlayer.Stats is { } stats && stats != null && !stats.IsDead() && !stats.IsDying())
        {
            stats.Hit(BearRules.SwipePlayer, false, ImpactType.Melee, 1f, false, bear.position, false, true);
            _count.HitPlayer++;
        }

        if (BoltNetwork.isClient)
            return;
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || actor.ClassId != VailActorClassId.Cannibal || actor.IsDead() || !InFront(bear, actor.transform.position, BearRules.SwipeReach))
                continue;
            actor.DamageActor(BearRules.SwipeOther, false);
            _count.HitCannibal++;
        }
    }

    private static void Note(Bear bear, string what)
    {
        _last = $"bear {bear.Id} {what}";
        CoreLog.Info($"bears: {_last}");
    }

    // ---- tests ----

    /// <summary>A new bear for a home without one.</summary>
    private static string Comes(BearRecord record, Vector3 found, Vector3 me)
    {
        if (record == null)
            _records.Add(record = new BearRecord());
        var world = VailWorldSimulation.Instance();
        if (record.Id != 0 && world.FindWorldActor(record.Id) is { } old)
            world.RemoveActor(old);
        var data = Wild.Spawn(VailActorTypeId.Moose, found);
        if (data == null)
            return "FAIL the game made nobody";
        (record.Id, record.X, record.Z, record.Health, record.BackAt) = (data.UniqueId, found.x, found.z, 1f, 0f);
        Write();
        _count = new Counts();
        return FormattableString.Invariant($"PASS bear {record.Id} comes {Vector3.Distance(found, me):0} m from here");
    }

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var first = words.FirstOrDefault();
        if (first == "look")
        {
            var (good, what) = (false, "no bear near");
            foreach (var actor in VailActorManager.GetActiveActors())
            {
                if (actor != null && BearBody.IsWorn(actor))
                    (good, what) = BearBody.Check(actor);
            }

            return $"{(good ? "PASS" : "FAIL")} {what}";
        }

        if (first is "seen" or "heard")
        {
            var (good, what) = first == "seen" ? BearBody.Seen() : BearBody.Heard();
            return $"{(good ? "PASS" : "FAIL")} {what}";
        }

        if (first == "hitme")
            return $"{(_count.HitPlayer > 0 ? "PASS" : "FAIL")} {_count}";
        if (first == "status" && BoltNetwork.isClient)
            return $"INFO {BearBody.Count} bears here, the host tells of {_news.Count}; {_count}";
        if (BoltNetwork.isClient)
            return "FAIL only the host knows";
        if (first is "on" or "off")
        {
            Settings.Bears.Value = first == "on";
            return $"PASS bears: {first}";
        }

        if (_records == null || !Decides)
            return $"FAIL off: setting {Settings.Bears.Value}, connection {Session.Ready}, patched {Creatures.Patched}";
        var now = Time.realtimeSinceStartup;
        var me = LocalPlayer.Transform.position;
        var near = Here.Where(b => !b.Dead && Wild.HasBody(b.Actor, b.Id)).OrderBy(b => Vector3.Distance(b.Actor.transform.position, me)).FirstOrDefault();
        var state = $"{_records.Count} homes, {_records.Count(r => r.Id != 0)} bears, {Here.Count} of them near a player and with a body" +
                    (near == null ? "" : FormattableString.Invariant($", the nearest {near.Id} {near.Mood} {Vector3.Distance(near.Actor.transform.position, me):0.0} m away, health {near.Actor.GetHealth():0} of {near.Actor.GetMaxHealth():0}, size {near.Actor.GetScaleMult():0.00}")) +
                    $"; {_count}; last: {_last}";
        string Check(bool good) => $"{(good ? "PASS" : "FAIL")} {state}";
        switch (first)
        {
            case "status":
                return $"INFO {state}";
            case "homes":
                return $"{(_records.Count == BearRules.Most ? "PASS" : "FAIL")} {string.Join(", ", _records.Select(r => FormattableString.Invariant($"{r.X:0} {r.Z:0}")))}";
            case "here" when words.Length <= 2:
                // The last bear without a body moves its home to a place near me.
                var far = words.Length == 2 && float.TryParse(words[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var given) ? given : 30f;
                var record = _records.LastOrDefault(r => Here.All(b => b.Record != r));
                Vector3? place = null;
                for (var i = 0; i < 12 && place == null; i++)
                    place = Wild.OnRing(me, far * 0.9f, far * 1.1f);
                if (place is not { } found)
                    return "FAIL no ground for a bear around here";
                return Comes(record, found, me);
            case "stage":
                return $"PASS {BearShow.Begin(me)}";
            case "staged":
                // Looks again where the player is now: trees far away are not there yet.
                if (!BearShow.Clear(now, me, out var view))
                    return $"FAIL {view}";
                return BearShow.Set ? $"PASS {view}" : BearShow.Enter(int.Parse((Comes(_records.LastOrDefault(r => Here.All(b => b.Record != r)), BearShow.Right, me) is var came && came.StartsWith("PASS") ? came.Split(' ')[2] : "0")), view);
            case "walks" or "runs" or "stands":
                var shown = Here.FirstOrDefault(b => BearShow.Has(b.Id) && !b.Dead && Wild.HasBody(b.Actor, b.Id));
                return shown == null ? $"FAIL no bear on the stage; {state}" : $"PASS {BearShow.Shows(first, shown.Actor)}";
            case "onstage":
                return Check(Here.Any(b => BearShow.Has(b.Id) && !b.Dead && Wild.HasBody(b.Actor, b.Id)));
            case "smooth":
                var (even, how) = BearBody.Smooth();
                return $"{(even ? "PASS" : "FAIL")} {how}";
            case "free":
                BearShow.End();
                return Check(near != null);
            case "near":
                return Check(near != null);
            case "calm" or "warns" or "attacks" or "goeshome":
                return Check(near != null && near.Mood.ToString().Equals(first, StringComparison.OrdinalIgnoreCase));
            case "roared":
                return Check(_count.Roars > 0);
            case "swiped":
                return Check(_count.Swipes > 0);
            case "charged":
                return Check(_count.Charges > 0);
            case "fled":
                return Check(_count.Fled > 0);
            case "fought":
                return Check(_count.Fought + _count.Hunts > 0);
            case "hitcannibal":
                return Check(_count.HitCannibal > 0);
            case "show" when near != null && words.Length == 2 && Enum.TryParse<BearAct>(words[1], true, out var act):
                Acts(near, act, now);
                return $"PASS bear {near.Id} {act}";
            case "kill" when near != null:
                near.Actor.DamageActor(near.Actor.GetHealth() + 1f, false);
                return $"PASS bear {near.Id} is killed";
            case "died":
                return Check(Here.Any(b => b.Dead) && Here.Where(b => b.Dead).All(b => b.Record.BackAt > 0f && BearBody.IsWorn(b.Actor)));
            default:
                return "FAIL core bears on, off, status, homes, here 30, near, look, seen, heard, calm, warns, attacks, goeshome, roared, swiped, charged, hitme, hitcannibal, fled, fought, show roars, show flinches, stage, staged, onstage, walks, runs, stands, smooth, free, kill, died";
        }
    }
}
