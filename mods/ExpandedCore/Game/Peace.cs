using System.Reflection;
using HarmonyLib;
using Sons.Ai.Vail;
using Sons.Characters;
using Sons.StatSystem;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Players earn the respect of a tribe by mercy, patience, food and help, and lose it by killing. The more respect, the calmer its people:
/// they warn, then leave the players alone, then are friends, and one tribe at a time can be an ally (<see cref="PeaceHelp"/>).
/// The host decides everything. A peaceful one is kept calm in two ways: his anger stays low, and attacks on players are refused.
/// Built on <see cref="Tribes"/>, which knows who is near and to which tribe he belongs. Numbers: <see cref="PeaceRules"/>, memory: <see cref="PeaceBook"/>.
/// </summary>
internal sealed class Peace : IFeature
{
    private const string DataName = "peace";
    private const string CampsName = "peace-camps", CrowdsName = "peace-allies", GuardsName = "peace-guards", ClothsName = "peace-cloths", PleaName = "peace-plea";
    private const float LookEvery = 1f;
    private const float HelpEvery = 0.5f;
    private const float TaskEvery = 0.5f;
    private const float SaveEvery = 5f;
    private const float NewsEvery = 7f;
    private const float Meets = 30f;
    private const float FindsCamp = 60f;
    private const float InCamp = 25f;
    private const float FoodNearCamp = 45f;
    private const float FoodWithin = 8f;
    private const float FoodAgain = 6f; // Hours.
    private const float DeedAgain = 2f; // Hours.
    private const float BacksOffAgain = 6f; // Hours.
    private const float MeetingLasts = 10f;
    private const float Provoked = 60f;
    private const float Warned = 30f;
    private const float Together = 40f;
    private const float CalmAnger = 15f;
    private const float SeesRed = 60f; // Below about 40 they never attack.
    private const int EdibleItem = (int)Sons.Items.Core.Types.Edible;
    private const int MostLines = 60;

    /// <summary>Item and how many. Small things that a tribe has.</summary>
    private static readonly (int Item, int Count)[][] Gifts =
    {
        new[] { ((int)ItemTools.Identifiers.DeerHide, 2) },
        new[] { ((int)ItemTools.Identifiers.Feather, 6) },
        new[] { ((int)ItemTools.Identifiers.Rope, 1), ((int)ItemTools.Identifiers.Cloth, 2) },
        new[] { ((int)ItemTools.Identifiers.Bone, 5), ((int)ItemTools.Identifiers.Skull, 1) },
    };

    /// <summary>One of a tribe that is not hostile.</summary>
    internal sealed class Kept
    {
        public VailActor Actor;
        public int Id;
        public string Name;
        public int Tribe;
        public Bond Bond;
        public Stat Fear;
        public Stat Anger;
        public Vector3 Position;
        public float WarnedUntil = -1f;
        public float CloseSince = -1f;
        public float HuntedAt = float.MinValue;
        public float CalmedAt;
        public int CalmedOften;
        public int Round;
        // For PeaceHelp.
        public bool Helps;
        public VailActor Target;
        public Vector3? Goal;
        public float OrderedAt;
        public float RestUntil;
        public bool Hurt;
    }

    private sealed class Beaten
    {
        public int Tribe;
        public float At;
        public float Least = 1f;
        public Vector3 Place;
    }

    /// <summary>How the players and a tribe that attacks them get on right now.</summary>
    private sealed class Encounter
    {
        public float Began = -1f;
        public float Last = -1f;
        public bool Hurt;
        public float KilledAt = float.MinValue;
        public float BlowAt = float.MinValue;
        public int Hits;
        public float HitsSince = float.MinValue; // Hours.
        public float BackedOffAt = float.MinValue; // Hours.
        public float SavedAt = float.MinValue, RivalAt = float.MinValue, FoodAt = float.MinValue; // Hours.
        public Bond? Announced;
        public bool Offered;
    }

    /// <summary>For tests.</summary>
    internal sealed class Counts
    {
        public int Called, Asked, Helped, Lost, Ignored, OnSight, Escorted, Refused, Calmed, Warned, Spared, BackedOff, Food, Gifts, Guards, HelpOrders, HelpTook, HelpHits, Provoked, Forgiven, Kept, Fell, Joined;

        public override string ToString() => $"attacks refused {Refused}, calmed {Calmed}, warned {Warned}, spared {Spared}, backed off {BackedOff}, food {Food}, gifts {Gifts}, guards sent {Guards}, " +
                                             $"orders to help {HelpOrders} (game took {HelpTook}), blows of allies {HelpHits}, provoked {Provoked}, hits forgiven {Forgiven}, people at peace at most {Kept}, " +
                                             $"called {Called}, asked for help {Asked}, helped {Helped}, lost {Lost}, ignored {Ignored}, rivals saw the cloth {OnSight}, walked with players {Escorted}, friends died {Fell}, new members {Joined}";
    }

    /// <summary>Normal men, the ones that "spawn MaleCannibal" brings.</summary>
    internal static readonly VailActorTypeId[] GuardKinds = { VailActorTypeId.Carl, VailActorTypeId.Andy, VailActorTypeId.Billy };

    private static readonly SafeMode Safe = new();
    private static readonly Dictionary<IntPtr, Kept> People = new();
    private static readonly Dictionary<int, int> TribeById = new();
    private static readonly Dictionary<int, Beaten> Hurts = new();
    private static readonly Dictionary<int, float> HitAt = new();
    private static readonly HashSet<int> SparedToday = new();
    private static readonly Dictionary<int, Encounter> Encounters = new();
    private static readonly Dictionary<IntPtr, bool> Buildings = new();
    private static readonly Queue<string> News = new();
    private static readonly Queue<string> Lines = new();
    private static readonly HashSet<int> KnownFood = new();
    private static readonly List<(GameObject Thing, float At)> Taken = new();
    private static readonly Dictionary<int, float> MeetingSince = new();
    private static PeaceBook _book;
    private static WorldData _readFrom;
    private static bool _patched;
    private static bool _changed;
    private static bool _published;
    private static int _sendGuards = -1;
    private static readonly HookMeter Hooked = new();
    private static Vector3? _testCamp;

    private float _nextLook, _nextHelp, _nextTask, _nextSave, _nextNews;
    private int _task;
    private int _round;
    private int _sparedDay;
    private readonly Dictionary<int, Vector3> _scannedAt = new();

    public string Name => "peace";
    public string Doing { get; private set; } = "";
    internal static Counts Count { get; private set; } = new();
    private static bool Watching { get; set; }
    private static bool Usable => _patched && !Safe.Off && Settings.Peace.Value && Session.Ready && !BoltNetwork.isClient && PlayerView.IsThere;
    internal static IEnumerable<Kept> Allies => People.Values.Where(p => p.Bond == Bond.Allied);

    public HookMeter Hooks => Hooked;

    public static void Patch(HarmonyLib.Harmony harmony)
    {
        HarmonyMethod Mine(string name) => new(typeof(Peace).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));
        MethodBase Of(Type type, string name) => AccessTools.Method(type, name) ?? throw new MissingMethodException(type.Name, name);
        try
        {
            var gate = Mine(nameof(BeforeAction));
            gate.priority = HarmonyLib.Priority.First;
            harmony.Patch(Of(typeof(VailActor), nameof(VailActor.PerformAction)), gate);
            harmony.Patch(Of(typeof(VailWorldSimulation), nameof(VailWorldSimulation.OnActorDied)), postfix: Mine(nameof(AfterDeath)));
            harmony.Patch(Of(typeof(VailWorldEvents), nameof(VailWorldEvents.CreateSearchParty)), postfix: Mine(nameof(AfterParty)));
            _patched = true;
        }
        catch (Exception e)
        {
            CoreLog.Fail($"peace: not possible: {e}");
        }
    }

    // ---- what others ask ----

    /// <summary>The tribe of somebody who is away from home, null for all others.</summary>
    internal static int? TribeOf(int id) => _book?.TribeOf(id);

    /// <summary>He belongs to a tribe that leaves the players alone, whatever he does right now.</summary>
    internal static bool IsAtPeace(int tribe) => Usable && _book != null && _book.BondOf(tribe, Tribes.Hours) >= Bond.Tolerated;

    /// <summary>He does not fight players now, so nobody fights him and no other feature makes him attack.</summary>
    internal static bool IsCalm(VailActor actor)
    {
        if (People.Count > 0 && Find(actor) is { } kept)
            return !IsWarned(kept, Time.realtimeSinceStartup);
        // Friends who were sent and have just appeared, or are still too far away to be looked at.
        return _book is { AllAtHome: false } && _book.TribeOf(actor.UniqueId) is { } tribe && IsAtPeace(tribe);
    }

    internal static bool HasAllies => People.Count > 0 && _book is { Ally: >= 0 };

    /// <summary>The tribe whose cloth he wears.</summary>
    internal static int? ClothOf(VailActor actor) => Find(actor) is { Bond: Bond.Allied } kept ? kept.Tribe : null;

    // ---- for Trading ----

    /// <summary>Null while there is no peace with anybody to think of.</summary>
    internal static PeaceBook Book => Usable && Tribes.Book != null && _readFrom == Worlds.Data ? _book : null;

    internal static IEnumerable<Kept> Friends => People.Values;
    internal static Kept FriendOf(int id) => People.Values.FirstOrDefault(p => p.Id == id);

    /// <summary>Somebody new belongs to this tribe, wherever he is.</summary>
    internal static void Joins(int id, int tribe, float until)
    {
        _book.Sent(id, tribe, until);
        _changed = true;
    }

    // ---- for PeaceCall ----

    internal static void Changed() => _changed = true;
    internal static void Did(int tribe, Deed deed) => Do(tribe, deed, Tribes.Hours);

    internal static void Traded(int tribe) => Do(tribe, Deed.Traded, Tribes.Hours);

    private static Kept Find(VailActor actor) => People.TryGetValue(actor.Pointer, out var kept) && kept.Id == actor.UniqueId ? kept : null;

    private static bool IsWarned(Kept kept, float now) => now < kept.WarnedUntil;

    private static Encounter With(int tribe)
    {
        if (!Encounters.TryGetValue(tribe, out var encounter))
            Encounters[tribe] = encounter = new Encounter();
        return encounter;
    }

    // ---- every frame ----

    public bool Prepare()
    {
        if (!Session.Ready || !PlayerView.MayPrepare)
            return false;
        Cloth.Prepare();
        PeaceCall.Prepare();
        if (BoltNetwork.isClient || !Usable)
            return true;
        if (Tribes.Book == null)
            return !Settings.Tribes.Value; // They are read a moment later.
        Read();
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || actor.IsDead() || actor.ClassId != VailActorClassId.Cannibal)
                continue;
            var kept = Make(actor, actor.UniqueId, 0);
            _ = (IsCalm(actor), Cannibals.MoveOf(actor, actor._activeThought), Wild.NetOf(actor), HuntsPlayer(actor));
            // Reads nothing and changes nothing, but compiles what a refused attack needs.
            kept.Bond = Bond.Allied;
            if (actor._activeThought is { } thought && actor.GetActiveGroup() is { } group)
            {
                _ = May(kept, group, actor._activeStimuli?.MonoStimuli?.TryCast<IStimuli>(), thought);
                if (actor._cooldowns is { } rests)
                    _ = rests.ContainsKey(group);
            }

            break;
        }

        PeaceHelp.Prepare();
        AllyCloth.Warm();
        WarmNews();
        Publish();
        return true;
    }

    /// <summary>With two of each, because sorting and searching is only compiled when there is something to sort (47 ms at the first alliance, measured).</summary>
    private static void WarmNews()
    {
        var crowd = PeaceNews.PackCrowds(PeaceNews.Group(new[] { (0f, 0f, false), (5f, 5f, false), (90f, 90f, true) }));
        var camps = PeaceNews.PackCamps(new[] { (0f, 0f, Bond.Allied), (90f, 90f, Bond.Friendly) });
        _ = PeaceNews.Cloths(PeaceNews.PackCloths(new[] { ("b", 1), ("a", 0) }));
        _ = PeaceNews.Pictures(camps, crowd, crowd, PeaceNews.PackPlace(1f, 1f), true, true, true, true);
        foreach (var kept in People.Values)
            _ = kept.Hurt;
        _ = Allies.Where(a => Wild.HasBody(a.Actor, a.Id)).Select(a => (a.Position.x, a.Position.z, a.Hurt)).ToList();
        _ = _book.Guards.Where(id => id < 0).ToList();
    }

    public void Reset()
    {
        Safe.Reset();
        People.Clear();
        TribeById.Clear();
        Hurts.Clear();
        HitAt.Clear();
        SparedToday.Clear();
        Encounters.Clear();
        Buildings.Clear();
        News.Clear();
        Lines.Clear();
        KnownFood.Clear();
        Taken.Clear();
        MeetingSince.Clear();
        _scannedAt.Clear();
        _book = null;
        _readFrom = null;
        _changed = _published = Watching = false;
        _sendGuards = -1;
        _testCamp = null;
        _nextLook = _nextHelp = _nextTask = _nextSave = _nextNews = 0f;
        _task = _round = _sparedDay = 0;
        Count = new Counts();
        PeaceHelp.Reset();
        Cloth.Reset();
        AllyCloth.Reset();
        PeaceCall.Reset();
        PeaceMembers.Reset();
        PeaceMap.Reset();
    }

    public void Update(float now)
    {
        if (!Session.Ready || !PlayerView.IsThere)
            return;
        if (!Server.IsDedicated)
        {
            Doing = "cloth and map";
            Cloth.Update(now, Session.State.Get(ClothsName));
            PeaceMap.Update(now, Session.State.Get(CampsName), Session.State.Get(CrowdsName), Session.State.Get(GuardsName), Session.State.Get(PleaName));
            AllyCloth.Update(now);
            PeaceCall.Input(now);
        }

        if (BoltNetwork.isClient)
            return;
        if (!Usable || Tribes.Book == null)
        {
            if (_published)
            {
                People.Clear();
                Publish();
            }

            return;
        }

        if (Time.timeScale == 0f)
            return;
        if (_readFrom != Worlds.Data || _book == null)
        {
            Doing = "reading";
            Read();
        }
        else if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            Doing = "who is near";
            Look(now);
        }
        else if (now >= _nextHelp && HasAllies)
        {
            _nextHelp = now + HelpEvery;
            Doing = "allies help";
            PeaceHelp.Update(now);
        }
        else if (now >= _nextTask)
        {
            _nextTask = now + TaskEvery;
            NextTask(now);
        }
        else if (_changed && now >= _nextSave)
        {
            _nextSave = now + SaveEvery;
            Doing = "saving";
            Write();
        }
    }

    private void NextTask(float now)
    {
        _task = (_task + 1) % 6;
        switch (_task)
        {
            case 0:
                Doing = "camps and their meetings";
                AtCamps(now);
                break;
            case 1:
                Doing = "what tribes think";
                Announce();
                break;
            case 2:
                Doing = "food";
                LookForFood(now);
                break;
            case 3:
                Doing = "guards";
                Guards();
                PeaceCall.Update(now);
                PeaceMembers.Update(now);
                break;
            case 4:
                Doing = "news";
                if (News.Count > 0 && now >= _nextNews)
                {
                    _nextNews = now + NewsEvery;
                    Tribes.Tell(News.Dequeue());
                }

                break;
            default:
                Doing = "tells the others";
                Publish();
                break;
        }
    }

    private static void Read()
    {
        _readFrom = Worlds.Data;
        People.Clear();
        Encounters.Clear();
        _book = new PeaceBook(Tribes.Book.Centres);
        var text = Worlds.Data.Parts.GetValueOrDefault(DataName);
        if (!_book.Load(text) && !string.IsNullOrEmpty(text))
            CoreLog.Fail("peace: what the tribes think could not be read, they begin anew");
        CoreLog.Info($"peace: {_book.Count} tribes, ally {(_book.Ally < 0 ? "none" : NameOf(_book.Ally))}, {_book.Camps.Count} camps found");
    }

    private static void Write()
    {
        _changed = false;
        Worlds.Data.Parts[DataName] = _book.Save();
    }

    internal static string NameOf(int tribe) => $"The tribe in the {Tribes.Book.NameOf(tribe)}";

    internal static void Say(string text)
    {
        if (News.Count < 6)
            News.Enqueue(text);
    }

    // ---- who is near ----

    private static Kept Make(VailActor actor, int id, int tribe) => new()
    {
        Actor = actor, Id = id, Tribe = tribe, Name = $"{actor.TypeId} {id}", Fear = Wild.StatOf(actor, "FearStat"), Anger = Wild.StatOf(actor, "AngerStat"), Position = actor.transform.position,
    };

    private void Look(float now)
    {
        var hours = Tribes.Hours;
        var players = Tribes.PlayerPlaces;
        _round++;
        TribeById.Clear();
        foreach (var (actor, id, tribe) in Tribes.NearPeople)
        {
            if (tribe < 0 || actor.IsDead())
                continue;
            TribeById[id] = tribe;
            var place = actor.transform.position;
            var distance = players.Count == 0 ? float.MaxValue : players.Min(p => Vector3.Distance(p, place));
            if (distance < Meets && _book.Meet(tribe, hours))
                _changed = true;
            var bond = _book.BondOf(tribe, hours);
            if (bond <= Bond.Wary && _book.Ally >= 0)
                bond = BondNow(actor, id, tribe, bond, place);
            var hunts = HuntsPlayer(actor);
            var known = Find(actor);
            if (bond == Bond.Hostile)
            {
                if (known != null)
                    People.Remove(actor.Pointer);
            }
            else
            {
                if (known == null)
                    People[actor.Pointer] = known = Make(actor, id, tribe);
                (known.Bond, known.Tribe, known.Position, known.Round) = (bond, tribe, place, _round);
                known.Hurt = actor.GetHealth() < actor.GetMaxHealth() * 0.3f;
                Calm(known, distance, hunts, now);
            }

            if (hunts && (known == null || known.Bond == Bond.Wary))
                Threatened(tribe, now);
            if (Hurts.TryGetValue(id, out var beaten))
            {
                beaten.Least = Math.Min(beaten.Least, actor.GetHealth() / Math.Max(1f, actor.GetMaxHealth()));
                beaten.Place = place;
            }
        }

        foreach (var gone in People.Where(p => p.Value.Round != _round).Select(p => p.Key).ToList())
            People.Remove(gone);
        Count.Kept = Math.Max(Count.Kept, People.Count);
        LookForMercy(players, now, hours);
    }

    /// <summary>Rivals of the ally attack the cloth on sight, and whoever attacks a camp of the ally does not warn anybody.</summary>
    private static Bond BondNow(VailActor actor, int id, int tribe, Bond bond, Vector3 place)
    {
        var attacks = _book.Plea is { } plea && plea.Attackers.Contains(id);
        var cloth = tribe == _book.RivalOf(_book.Ally) ? AllyCloth.Nearest(place) : float.MaxValue;
        if (cloth < PeaceRules.RivalSees && !actor.IsInCombatAwareState() && !Tribes.RunsHome(actor) && Wild.StatOf(actor, "FearStat") is not { _currentValue: > 60f }
            && Wild.StatOf(actor, "AngerStat") is { } anger && anger._currentValue < SeesRed)
        {
            anger._currentValue = SeesRed + 15f; // It fades at once.
            Count.OnSight++;
            Note($"{actor.TypeId} {id} sees the cloth of his rivals");
        }

        return PeaceRules.Of(bond, attacks, cloth);
    }

    /// <summary>He is in a fight and has chosen a player.</summary>
    private static bool HuntsPlayer(VailActor actor) =>
        actor.IsInCombatAwareState() && actor._activeStimuli?.MonoStimuli is { } goal && goal != null && Tribes.IsPlayer(goal.Pointer);

    private static void Calm(Kept kept, float distance, bool hunts, float now)
    {
        if (IsWarned(kept, now))
        {
            // Whoever walks away is not followed by a wary one.
            if (kept.Bond == Bond.Wary && distance > Together)
                kept.WarnedUntil = -1f;
            return;
        }

        Cannibals.LetGo(kept.Actor);
        if (kept.Bond == Bond.Wary)
        {
            if (hunts)
                kept.HuntedAt = now;
            // Between two actions he has nobody in mind for a moment: that does not start the warning anew.
            if (distance > PeaceRules.TooClose + 3f || now - kept.HuntedAt > PeaceRules.Hesitates)
            {
                kept.CloseSince = -1f;
            }
            else if (distance < PeaceRules.TooClose)
            {
                if (kept.CloseSince < 0f)
                    kept.CloseSince = now;
                if (now - kept.CloseSince < PeaceRules.WarnsFor)
                    return;
                kept.WarnedUntil = now + Warned;
                kept.CloseSince = -1f;
                Count.Warned++;
                Note($"{kept.Name} has warned long enough");
            }

            return;
        }

        if (kept.Helps)
            return;
        // In a fight with somebody else he needs his anger.
        if (!hunts && kept.Actor.IsInCombatAwareState() && kept.Actor._activeStimuli?.MonoStimuli is { } other && other != null && other.ParentActor != null)
            return;
        if (kept.Anger is { } anger && anger._currentValue > CalmAnger)
            anger._currentValue = CalmAnger;
        if (kept.Fear is { } fear && fear._currentValue > 40f)
            fear._currentValue = 40f;
        if (now - kept.CalmedAt > 30f)
            kept.CalmedOften = 0;
        // Whoever keeps looking at a player cannot attack anyway, so he is not pulled around every two seconds.
        if (!hunts || now - kept.CalmedAt < Math.Min(2f + 2f * kept.CalmedOften, 12f) || Cannibals.Busy(kept.Actor))
            return;
        kept.CalmedAt = now;
        kept.CalmedOften++;
        Count.Calmed++;
        Orders.Told(kept.Actor, "peace", "calm down");
        kept.Actor.InterruptCurrentAction(InterruptReason.LostStimuli);
        kept.Actor.SetCurrentState(State.World, false);
        Note($"{kept.Name} ({kept.Bond}) lets go of a player");
    }

    // ---- mercy and patience ----

    private static void Threatened(int tribe, float now)
    {
        var encounter = With(tribe);
        if (encounter.Began < 0f)
            (encounter.Began, encounter.Hurt) = (now, false);
        encounter.Last = now;
    }

    private void LookForMercy(IReadOnlyList<Vector3> players, float now, float hours)
    {
        foreach (var (tribe, encounter) in Encounters)
        {
            if (encounter.Began < 0f || now - encounter.Last < 20f)
                continue;
            var patient = PeaceRules.IsBackedOff(encounter.Last - encounter.Began, now - encounter.Last, encounter.Hurt);
            encounter.Began = -1f;
            if (!patient || hours - encounter.BackedOffAt < BacksOffAgain)
                continue;
            encounter.BackedOffAt = hours;
            Count.BackedOff++;
            Do(tribe, Deed.BackedOff, hours);
        }

        var day = (int)(hours / 24f);
        if (day != _sparedDay)
        {
            _sparedDay = day;
            SparedToday.Clear();
            HitAt.Clear();
        }

        foreach (var (id, beaten) in Hurts.ToList())
        {
            var distance = players.Count == 0 ? 0f : players.Min(p => Vector3.Distance(p, beaten.Place));
            if (PeaceRules.IsSpared(beaten.Least, now - beaten.At, now - With(beaten.Tribe).KilledAt, distance))
            {
                Hurts.Remove(id);
                if (VailWorldSimulation.Instance().FindWorldActor(id) is not { } data || !data.IsLiving() || !SparedToday.Add(id))
                    continue;
                Count.Spared++;
                Note($"{id} was beaten and may live");
                Do(beaten.Tribe, Deed.Spared, hours);
            }
            else if (now - beaten.At > 120f)
            {
                Hurts.Remove(id);
            }
        }
    }

    private static void Do(int tribe, Deed deed, float hours)
    {
        var (before, after) = _book.Do(tribe, deed, hours);
        _changed = true;
        Note(FormattableString.Invariant($"{NameOf(tribe)}: {deed}, respect {_book.RespectOf(tribe, hours):0}, {before} to {after}, closed for {_book.ClosedFor(tribe, hours):0} h"));
        if (after >= before)
            return;
        // At once, not at the next look.
        foreach (var (body, kept) in People.Where(p => p.Value.Tribe == tribe).ToList())
        {
            kept.Bond = after;
            kept.Helps = false;
            if (after == Bond.Hostile)
                People.Remove(body);
        }
    }

    /// <summary>What changed since the last time, whatever the reason was. Time alone can do it too.</summary>
    private static void Announce()
    {
        var hours = Tribes.Hours;
        for (var tribe = 0; tribe < _book.Count; tribe++)
        {
            var encounter = With(tribe);
            var bond = _book.BondOf(tribe, hours);
            if (encounter.Announced is { } last && last != bond)
            {
                Say(NameOf(tribe) + (bond > last, bond) switch
                {
                    (true, Bond.Wary) => " respects you a little. They will warn you before they attack.",
                    (true, Bond.Tolerated) => " leaves you alone, as long as you leave them alone.",
                    (true, Bond.Friendly) => " is friendly now. They will not raid you.",
                    (true, Bond.Allied) => " is your ally now. They wear a dark cloth and fight beside you.",
                    (false, Bond.Hostile) => " is your enemy again.",
                    (false, Bond.Allied) => " is your ally.",
                    _ => " trusts you less now.",
                });
            }

            encounter.Announced = bond;
            var offers = _book.Offers(tribe, hours);
            if (offers && !encounter.Offered)
            {
                Say($"{NameOf(tribe)} wants to be your ally. If you agree, more than half of you stand together in one of their camps for {MeetingLasts:0} seconds." +
                    (_book.Ally < 0 ? "" : $" This ends the alliance with the {Tribes.Book.NameOf(_book.Ally)}."));
            }

            encounter.Offered = offers;
        }
    }

    // ---- camps ----

    internal static IEnumerable<(Vector3 Place, int Tribe)> Camps()
    {
        if (_testCamp is { } test)
            yield return (test, Tribes.TribeHere(test));
        foreach (var camp in Tribes.Camps)
            yield return camp;
    }

    private static float Flat(Vector3 a, Vector3 b) => Tactics.Distance(a.x, a.z, b.x, b.z);

    private static void AtCamps(float now)
    {
        var players = Tribes.PlayerPlaces;
        var hours = Tribes.Hours;
        var meetings = new HashSet<int>();
        foreach (var (place, tribe) in Camps())
        {
            if (!players.Any(p => Vector3.Distance(p, place) < FindsCamp))
                continue;
            if (_book.Find(place.x, place.z))
            {
                _changed = true;
                Note($"a camp of the {Tribes.Book.NameOf(tribe)} was found");
            }

            var there = players.Where(p => Flat(p, place) < InCamp && Math.Abs(p.y - place.y) < 15f).ToList();
            if (there.Count == 0)
                continue;
            if (_book.GiftIsDue(tribe, hours))
                Give(tribe, there[0], place, hours);
            if (_book.Offers(tribe, hours) && PeaceRules.Agrees(there.Count, players.Count))
                meetings.Add(tribe);
        }

        foreach (var over in MeetingSince.Keys.Where(t => !meetings.Contains(t)).ToList())
            MeetingSince.Remove(over);
        foreach (var tribe in meetings)
        {
            if (MeetingSince.TryAdd(tribe, now) || now - MeetingSince[tribe] < MeetingLasts)
                continue;
            MeetingSince.Remove(tribe);
            var old = _book.Accept(tribe, hours);
            _changed = true;
            Note($"alliance with the {Tribes.Book.NameOf(tribe)}, before: {old}");
            break;
        }
    }

    internal static void Give(int tribe, Vector3 player, Vector3 camp, float hours)
    {
        _book.Gave(tribe, hours);
        _changed = true;
        var way = camp - player;
        way.y = 0f;
        var place = player + (way.sqrMagnitude < 1f ? Vector3.forward : way.normalized) * 2f + Vector3.up * 1.5f;
        var dropped = 0;
        foreach (var (item, count) in Gifts[UnityEngine.Random.Range(0, Gifts.Length)])
        {
            var prefab = ItemTools.GetPickupPrefab(item);
            for (var i = 0; i < count && prefab != null; i++, dropped++)
                PrinterItems.Spawn(prefab.gameObject, place + new Vector3(UnityEngine.Random.Range(-0.4f, 0.4f), 0.1f * i, UnityEngine.Random.Range(-0.4f, 0.4f)), Quaternion.identity);
        }

        if (dropped == 0)
        {
            CoreLog.Fail("peace: the gift was not found in the game");
            return;
        }

        Count.Gifts++;
        Say($"{NameOf(tribe)} left a gift for you.");
    }

    // ---- food ----

    /// <summary>Food that somebody drops close to a camp. What lay there before does not count.</summary>
    private void LookForFood(float now)
    {
        for (var i = Taken.Count - 1; i >= 0; i--)
        {
            if (now < Taken[i].At)
                continue;
            if (Taken[i].Thing != null)
                PrinterItems.Destroy(Taken[i].Thing);
            Taken.RemoveAt(i);
        }

        var players = Tribes.PlayerPlaces;
        var hours = Tribes.Hours;
        for (var i = 0; i < players.Count; i++)
        {
            var place = players[i];
            var camp = Camps().Where(c => Vector3.Distance(c.Place, place) < FoodNearCamp).OrderBy(c => Vector3.Distance(c.Place, place)).Select(c => (int?)c.Tribe).FirstOrDefault();
            if (camp is not { } tribe)
            {
                _scannedAt.Remove(i);
                continue;
            }

            Vector3? before = _scannedAt.TryGetValue(i, out var last) ? last : null;
            _scannedAt[i] = place;
            foreach (var found in Physics.OverlapSphere(place, FoodWithin, 1 << LayerMask.NameToLayer("PickUp"), QueryTriggerInteraction.Collide))
            {
                var pickUp = found.GetComponentInParent<Sons.Gameplay.PickUp>();
                if (pickUp == null || !KnownFood.Add(pickUp.GetInstanceID()))
                    continue;
                // It was not there at the last look, and that place was looked at.
                if (before is not { } old || Vector3.Distance(old, pickUp.transform.position) > FoodWithin - 1f || pickUp._infinite || !pickUp.IsDynamic())
                    continue;
                if (pickUp.GetItemData() is not { } item || item == null || ((int)item._type & EdibleItem) == 0)
                    continue;
                var thing = pickUp._destroyTarget != null ? pickUp._destroyTarget : pickUp.gameObject;
                var encounter = With(tribe);
                if (hours - encounter.FoodAt < FoodAgain)
                    continue;
                encounter.FoodAt = hours;
                Taken.Add((thing, now + 60f));
                Count.Food++;
                Note($"food for the {Tribes.Book.NameOf(tribe)}: {item._name}");
                Do(tribe, Deed.Food, hours);
                Say($"{NameOf(tribe)} takes your food.");
            }
        }

        if (KnownFood.Count > 3000)
            KnownFood.Clear();
    }

    // ---- raids and guards ----

    /// <summary>Asked before somebody of this tribe raids.</summary>
    /// <returns>True: nobody comes. False: their rivals come instead, who are put into <paramref name="tribe"/>. Null: peace has nothing to say.</returns>
    internal static bool? Raid(ref int tribe)
    {
        if (!Usable || _book == null || tribe < 0)
            return null;
        var hours = Tribes.Hours;
        var bond = _book.BondOf(tribe, hours);
        if (!Tribes.ByChance(PeaceRules.StaysHome(bond)))
            return null;
        var rival = _book.RivalOf(tribe);
        if (bond < Bond.Friendly || rival < 0 || _book.BondOf(rival, hours) >= Bond.Tolerated || !Tribes.ByChance(PeaceRules.RivalComes))
            return true;
        tribe = rival;
        return false;
    }

    /// <summary>A raid of this tribe is being made right now.</summary>
    internal static void Comes(int tribe) => _raiders = tribe;

    private static int _raiders = -1;

    /// <summary>Raiders start at a camp near the players, which may be the camp of others.</summary>
    private static void AfterParty(VailWorldEvents.RunningEvent evt)
    {
        var tribe = _raiders;
        _raiders = -1;
        if (tribe < 0 || !Usable || _book == null || evt?._actors == null)
            return;
        try
        {
            var hours = Tribes.Hours;
            foreach (var actor in evt._actors)
            {
                if (actor != null)
                    _book.Sent(actor.UniqueId, tribe, hours + 48f);
            }

            Scouts.RaidComes(tribe, evt);
            _changed = true;
            if (_book.Ally >= 0 && _book.Ally != tribe && hours >= _book.NextGuards)
                _sendGuards = tribe;
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static void Guards()
    {
        var hours = Tribes.Hours;
        var world = VailWorldSimulation.Instance();
        foreach (var id in _book.Over(hours))
        {
            var data = world.FindWorldActor(id);
            if (data != null && data.IsLiving())
            {
                if (VailActorManager.FindActiveActor(data) != null)
                    continue; // Not before somebody's eyes.
                world.RemoveActor(data);
            }

            _book.Forget(id);
            _changed = true;
        }

        if (_sendGuards < 0)
            return;
        var from = _sendGuards;
        _sendGuards = -1;
        Send(from, hours);
    }

    private static int Send(int against, float hours)
    {
        var players = Wild.PlayersOutside();
        if (_book.Ally < 0 || players.Count == 0)
            return 0;
        var player = players[UnityEngine.Random.Range(0, players.Count)];
        var sent = 0;
        for (var i = 0; i < 12 && sent < PeaceRules.Guards; i++)
        {
            if (Wild.OnRing(player, 70f, 110f) is not { } place)
                continue;
            var data = Wild.Spawn(GuardKinds[sent % GuardKinds.Length], place);
            if (data == null)
                break;
            data.SetDestination(player, false);
            _book.Sent(data.UniqueId, _book.Ally, hours + PeaceRules.GuardsStay, true);
            sent++;
        }

        if (sent == 0)
            return 0;
        _book.NextGuards = hours + PeaceRules.GuardsEvery;
        _changed = true;
        Count.Guards += sent;
        Say($"Your allies warn you: {(against < 0 ? "enemies are" : $"the tribe in the {Tribes.Book.NameOf(against)} is")} on the way. Some of your allies come to help.");
        return sent;
    }

    // ---- for every player ----

    internal static void Publish()
    {
        _published = Usable && _book != null && Tribes.Book != null;
        if (!_published)
        {
            foreach (var name in new[] { CampsName, CrowdsName, GuardsName, ClothsName, PleaName, AllyCloth.SharedName, PeaceCall.AllyName })
                Session.State.Set(name, "");
            return;
        }

        var hours = Tribes.Hours;
        var allies = Allies.Where(a => Wild.HasBody(a.Actor, a.Id)).ToList();
        var crowd = allies.Select(a => (a.Position.x, a.Position.z, a.Hurt)).ToList();
        if (Virginia.On && Virginia.Falls.Down && Virginia.Body is { } her && her != null)
            crowd.Add((her.transform.position.x, her.transform.position.z, true));
        // On their way: nobody sees them yet.
        var guards = new List<(float, float, bool)>();
        foreach (var id in _book.Guards.Where(id => allies.All(a => a.Id != id)))
        {
            if (VailWorldSimulation.Instance().FindWorldActor(id) is { } data && data.IsLiving())
                guards.Add((data.Position().x, data.Position().z, false));
        }

        Session.State.Set(CampsName, PeaceNews.PackCamps(_book.Camps.Select(c => (c.X, c.Z, _book.BondOf(Tribes.TribeHere(c.X, c.Z), hours)))));
        Session.State.Set(CrowdsName, PeaceNews.PackCrowds(PeaceNews.Group(crowd)));
        Session.State.Set(GuardsName, PeaceNews.PackCrowds(PeaceNews.Group(guards)));
        Session.State.Set(PleaName, _book.Plea is { } plea ? PeaceNews.PackPlace(plea.X, plea.Z) : "");
        Session.State.Set(PeaceCall.AllyName, _book.Ally < 0 ? "" : $"{_book.Ally}");
        Session.State.Set(AllyCloth.SharedName, AllyCloth.Pack(_book.Ally));
        Session.State.Set(ClothsName, BoltNetwork.isRunning ? PeaceNews.PackCloths(allies.Select(a => (Wild.NetOf(a.Actor), a.Tribe))) : "");
    }

    // ---- what the game and Tribes tell ----

    /// <summary>Called when somebody begins something new. An attack on a player is refused while there is peace, and he goes on with what he did.</summary>
    private static bool BeforeAction(VailActor __instance, Group group, IStimuli stimuli, Thought thought)
    {
        if (People.Count == 0 || group == null || thought == null || !People.TryGetValue(__instance.Pointer, out var kept))
            return true;
        var start = HookMeter.Begin();
        var may = true;
        try
        {
            may = !Usable || kept.Id != __instance.UniqueId || May(kept, group, stimuli, thought);
            if (!may)
            {
                Count.Refused++;
                // Otherwise he asks again in every frame.
                // Whoever helps needs the same attack for his enemy.
                if (__instance._cooldowns is { } rests)
                    rests[group] = Time.time + (kept.Helps ? 1f : 4f);
            }
        }
        catch (Exception e)
        {
            Failed(e);
        }

        var took = Hooked.End(start);
        if (took > 5.0)
            CoreLog.Info(FormattableString.Invariant($"peace: looking at \"{group._name}\" of {kept.Name} took {took:0.0} ms"));
        return may;
    }

    private static bool May(Kept kept, Group group, IStimuli stimuli, Thought thought)
    {
        if (Creatures.IsUrgent(group) || IsWarned(kept, Time.realtimeSinceStartup))
            return true;
        if (kept.Bond >= Bond.Tolerated && AgainstBuildings(thought))
            return false;
        // In a fight for the players nothing else counts, or he stops on his way to look at a player.
        if (kept.Helps)
            return kept.Target is { } enemy && enemy != null && stimuli != null && enemy.ActorStimuli is { } wanted && wanted != null && wanted.Pointer == stimuli.Pointer;
        return stimuli == null || !Tribes.IsPlayer(stimuli.Pointer) || PeaceRules.MayDo(kept.Bond, Cannibals.MoveOf(kept.Actor, thought), false);
    }

    private static bool AgainstBuildings(Thought thought)
    {
        if (Buildings.TryGetValue(thought.Pointer, out var against))
            return against;
        var sequence = thought.GetSequence();
        return Buildings[thought.Pointer] = sequence != null && sequence.name.Contains("Structure", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A player hit somebody, called before the damage is done.</summary>
    internal static void Hurt(VailActor actor, string player)
    {
        if (!Usable || _book == null)
            return;
        var now = Time.realtimeSinceStartup;
        var id = actor.UniqueId;
        HitAt[id] = now;
        var kept = Find(actor);
        if (kept == null && !TribeById.ContainsKey(id))
            return;
        var tribe = kept?.Tribe ?? TribeById[id];
        var encounter = With(tribe);
        encounter.Hurt = true;
        if (kept == null || IsWarned(kept, now) || kept.Bond == Bond.Wary)
        {
            if (!Hurts.TryGetValue(id, out var beaten))
                Hurts[id] = beaten = new Beaten { Tribe = tribe, Place = actor.transform.position };
            beaten.At = now;
            if (kept is { Bond: Bond.Wary } && !IsWarned(kept, now))
                Provoke(kept, now);
            return;
        }

        // In the middle of a fight it happens.
        if (kept.Helps || now - encounter.BlowAt < PeaceRules.OneBlow)
        {
            encounter.BlowAt = now;
            return;
        }

        encounter.BlowAt = now;
        var hours = Tribes.Hours;
        if (hours - encounter.HitsSince > PeaceRules.ForgetsHits)
            (encounter.Hits, encounter.HitsSince) = (0, hours);
        if (++encounter.Hits <= PeaceRules.Forgives(kept.Bond))
        {
            Count.Forgiven++;
            Note($"{kept.Name} was hit and forgives");
            Say($"{NameOf(tribe)} does not strike back this time. Do not hit them again.");
            return;
        }

        Do(tribe, Deed.HitFriend, hours);
        Provoke(kept, now);
    }

    /// <summary>A player hit Kelvin or Virginia. Friends who see it think less of the players.</summary>
    internal static void HurtCompanion(Vector3 place)
    {
        if (!Usable || _book == null)
            return;
        foreach (var tribe in People.Values.Where(k => k.Bond >= Bond.Friendly && Vector3.Distance(k.Position, place) < Together).Select(k => k.Tribe).Distinct().ToList())
        {
            Do(tribe, Deed.HitCompanion, Tribes.Hours);
            Say($"{NameOf(tribe)} does not like how you treat your companions.");
        }
    }

    /// <summary>He and his friends close by fight now, as in the game.</summary>
    private static void Provoke(Kept hit, float now)
    {
        Count.Provoked++;
        Note($"{hit.Name} ({hit.Bond}) was provoked");
        foreach (var kept in People.Values.Where(k => k.Tribe == hit.Tribe && Vector3.Distance(k.Position, hit.Position) < Together))
        {
            kept.WarnedUntil = now + Provoked;
            kept.Helps = false;
            if (kept.Anger is { } anger && anger._currentValue < 70f)
                anger._currentValue = 70f;
        }
    }

    /// <summary>Somebody came home and told what he saw.</summary>
    internal static void Learned(int tribe, Story story)
    {
        if (Usable && _book != null && PeaceRules.Of(story) is { } deed)
            Do(tribe, deed, Tribes.Hours);
    }

    private static void AfterDeath(WorldSimActor deadActor, bool killedByPlayer)
    {
        if (deadActor == null || !Usable || _book == null || Tribes.Book == null || deadActor.ClassId is not (VailActorClassId.Cannibal or VailActorClassId.Creepy))
            return;
        var start = HookMeter.Begin();
        try
        {
            Died(deadActor, killedByPlayer);
        }
        catch (Exception e)
        {
            Failed(e);
        }

        Hooked.End(start);
    }

    private static void Died(WorldSimActor dead, bool byPlayer)
    {
        var (id, place, now, hours) = (dead.UniqueId, dead.Position(), Time.realtimeSinceStartup, Tribes.Hours);
        Hurts.Remove(id);
        if (dead.ClassId == VailActorClassId.Creepy)
        {
            if (!byPlayer)
                return;
            foreach (var tribe in TribesNear(place, 35f))
                Once(tribe, Deed.Saved, hours, e => e.SavedAt, e => e.SavedAt = hours);
            return;
        }

        var body = People.Where(p => p.Value.Id == id).Select(p => p.Key).FirstOrDefault();
        var kept = body == IntPtr.Zero ? null : People[body];
        int? known = kept != null ? kept.Tribe : TribeById.TryGetValue(id, out var near) ? near : _book.TribeOf(id);
        if (known is not { } of)
            return;
        if (kept != null)
            People.Remove(body);
        TribeById.Remove(id);
        if (_book.TribeOf(id) != null)
            _book.Forget(id);
        if (!byPlayer)
        {
            if (kept is { Bond: Bond.Allied })
                Say("One of your allies died.");
            Mourn(of, dead, place, hours);
            return;
        }

        var encounter = With(of);
        encounter.KilledAt = now;
        encounter.Hurt = true;
        if (kept is { Bond: >= Bond.Tolerated })
        {
            // A trap, or a shot that went astray in a common fight, is no betrayal.
            var meant = !kept.Helps && HitAt.TryGetValue(id, out var hit) && now - hit < 60f;
            var deed = !meant ? Deed.HitFriend : IsWarned(kept, now) ? Deed.Killed : Deed.Betrayed;
            Do(of, deed, hours);
            if (deed == Deed.Betrayed)
            {
                Say($"You killed one of your friends. {NameOf(of)} will not forget it.");
                Tribes.Hates(of, Tribes.KillerOf(id));
            }

            // Whoever was killed on purpose has made enemies of them: nobody comes for him.
            Mourn(of, dead, place, hours);
        }

        // The enemy of my enemy.
        var rival = _book.RivalOf(of);
        if (rival >= 0 && TribesNear(place, Together).Contains(rival))
            Once(rival, Deed.FoughtRival, hours, e => e.RivalAt, e => e.RivalAt = hours);
    }

    /// <summary>Friends find somebody new for him: <see cref="PeaceMembers"/>.</summary>
    private static void Mourn(int tribe, WorldSimActor dead, Vector3 place, float hours)
    {
        if (!_book.Fell(tribe, place.x, place.z, (int)dead.TypeId, hours))
            return;
        _changed = true;
        Count.Fell++;
        Note($"{dead.TypeId} {dead.UniqueId} of the {Tribes.Book.NameOf(tribe)} died, somebody new will come");
    }

    private static HashSet<int> TribesNear(Vector3 place, float within) =>
        Tribes.NearPeople.Where(n => n.Tribe >= 0 && !n.Actor.IsDead() && Vector3.Distance(n.Actor.transform.position, place) < within).Select(n => n.Tribe).ToHashSet();

    private static void Once(int tribe, Deed deed, float hours, Func<Encounter, float> last, Action<Encounter> set)
    {
        var encounter = With(tribe);
        if (hours - last(encounter) < DeedAgain)
            return;
        set(encounter);
        Do(tribe, deed, hours);
    }

    private static void Failed(Exception e)
    {
        CoreLog.Fail($"peace: {e}");
        if (Safe.Error(Time.realtimeSinceStartup))
            CoreLog.Fail("peace: too many errors, as in the game until the main menu");
    }

    // ---- tests ----

    internal static void Note(string text)
    {
        if (!Watching)
            return;
        CoreLog.Info($"peace: {text}");
        Lines.Enqueue(text);
        if (Lines.Count > MostLines)
            Lines.Dequeue();
    }

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var what = words.FirstOrDefault() ?? "";
        var number = words.Length > 1 && int.TryParse(words[1], out var n) ? n : 1;
        string Check(bool good, string about = null) => $"{(good ? "PASS" : "FAIL")} {about ?? Count.ToString()}";
        switch (what)
        {
            // These work on a guest too.
            case "cloth":
                return Check(Cloth.Count >= number, Cloth.Describe());
            case "nocloth":
                return Check(Cloth.Count == 0, Cloth.Describe());
            case "icons":
                PeaceMap.Show(Session.State.Get(CampsName), Session.State.Get(CrowdsName), Session.State.Get(GuardsName), Session.State.Get(PleaName));
                var part = words.ElementAtOrDefault(1) ?? "";
                var shown = MapLayer.Shown.Keys.Where(k => k.StartsWith("tribe:")).ToList();
                return Check(shown.Any(k => k.Contains(part)), $"{shown.Count} pictures of tribes: {string.Join(", ", shown.Take(8))}");
            case "noicons":
                PeaceMap.Show(Session.State.Get(CampsName), Session.State.Get(CrowdsName), Session.State.Get(GuardsName), Session.State.Get(PleaName));
                return Check(PeaceMap.Count == 0, $"{PeaceMap.Count} pictures of tribes");
        }

        // Some of these work on a guest too.
        if (AllyCloth.Test(what, words) is { } worn)
            return worn;
        if (PeaceCall.Test(what) is { } called)
            return called;
        if (PeaceMembers.Test(what) is { } member)
            return member;
        if (BoltNetwork.isClient)
            return "FAIL only the host knows";
        if (what is "on" or "off")
        {
            Settings.Peace.Value = what == "on";
            return $"PASS peace with tribes: {what}";
        }

        if (!Usable || _book == null || Tribes.Book is not { } tribes)
            return $"FAIL peace is off: setting {Settings.Peace.Value}, tribes {Settings.Tribes.Value}, patched {_patched}, too many errors {Safe.Off}";
        var hours = Tribes.Hours;
        var me = LocalPlayer.Transform.position;
        var here = Tribes.TribeHere(me);
        var state = FormattableString.Invariant($"here the {tribes.NameOf(here)}: {_book.BondOf(here, hours)}, respect {_book.RespectOf(here, hours):0}, closed for {_book.ClosedFor(here, hours):0} h, rival {_book.RivalOf(here)}, ally {_book.Ally}");
        switch (what)
        {
            case "watch":
                Watching = true;
                Lines.Clear();
                Count = new Counts();
                return Check(_book.Count > 1, state);
            case "unwatch":
                Watching = false;
                _testCamp = null;
                return "PASS";
            case "count":
                Count = new Counts();
                return "PASS counted from now on";
            case "last":
                return $"INFO {string.Join(" | ", Lines.TakeLast(6))}";
            case "status":
                var now = Time.realtimeSinceStartup;
                return $"INFO {state}; {string.Join(", ", People.Values.Select(k => FormattableString.Invariant($"{k.Name} {k.Bond}{(k.Helps ? " helps" : "")}{(IsWarned(k, now) ? " fights" : "")} anger {k.Anger?._currentValue ?? -1f:0}")))}; {Count}";
            case "make" when words.Length == 2 && Enum.TryParse<Bond>(words[1], true, out var bond) && Enum.IsDefined(bond):
                _book.Force(here, bond switch { Bond.Hostile => 0f, Bond.Wary => 30f, Bond.Tolerated => 50f, Bond.Friendly => 70f, _ => 90f }, hours);
                if (bond == Bond.Allied)
                    _book.Accept(here, hours);
                With(here).Hits = 0;
                With(here).FoodAt = With(here).SavedAt = With(here).RivalAt = With(here).BackedOffAt = float.MinValue;
                SparedToday.Clear();
                _changed = true;
                return Check(_book.BondOf(here, hours) == bond, $"the {tribes.NameOf(here)} is {_book.BondOf(here, hours)}");
            case "offer":
                _book.Force(here, 90f, hours);
                return Check(_book.Offers(here, hours), state);
            case "is" when words.Length == 2 && Enum.TryParse<Bond>(words[1], true, out var wanted):
                return Check(_book.BondOf(here, hours) == wanted, state);
            case "respect":
                return Check(_book.RespectOf(here, hours) >= number, state);
            case "ally":
                // Wherever the player stands now.
                return Check(_book.Ally >= 0 && _book.BondOf(_book.Ally, hours) == Bond.Allied && (words.Length == 1 || _book.RespectOf(_book.Ally, hours) >= number), $"{state}; respect of the ally {(_book.Ally < 0 ? 0f : _book.RespectOf(_book.Ally, hours)):0}");
            case "camphere":
                _testCamp = me;
                return "PASS for this test a camp is here";
            case "kept":
                return Check(People.Values.Count >= number, $"{People.Values.Count} people at peace near the players; people near and their tribes: {string.Join(", ", Tribes.NearPeople.Where(p => !p.Actor.IsDead()).Take(8).Select(p => $"{p.Id} {p.Tribe}"))}; sent: {PeaceCall.Describe()}; {state}");
            case "quiet":
                var hunters = Tribes.NearPeople.Where(p => !p.Actor.IsDead() && Vector3.Distance(p.Actor.transform.position, me) < 60f).ToList();
                bool Goes(VailActor a) => HuntsPlayer(a) && Cannibals.MoveOf(a, a._activeThought) is Move.Attack or Move.Charge or Move.Flank;
                return Check(hunters.Count > 0 && hunters.All(p => !Goes(p.Actor)), $"{hunters.Count(p => Goes(p.Actor))} of {hunters.Count} near go for a player, {hunters.Count(p => HuntsPlayer(p.Actor))} look at one; {Count}");
            case "spared":
                return Check(Count.Spared >= number);
            case "backedoff":
                return Check(Count.BackedOff >= number);
            case "warned":
                return Check(Count.Warned >= number);
            case "food":
                return Check(Count.Food >= number);
            case "gift":
                return Check(Count.Gifts >= number);
            case "forgiven":
                return Check(Count.Forgiven >= number);
            case "provoked":
                return Check(Count.Provoked >= number);
            case "helped":
                return Check(Count.HelpTook >= number, $"{Count}; now: {PeaceHelp.Describe()}");
            case "hits":
                return Check(Count.HelpHits >= number, $"{Count}; now: {PeaceHelp.Describe()}");
            case "guards":
                return Check(Count.Guards >= number);
            case "called":
                return Check(Count.Called >= number);
            case "asked":
                return Check(Count.Asked >= number);
            case "helpedcamp":
                return Check(Count.Helped >= number);
            case "ignored":
                return Check(Count.Ignored >= number);
            case "onsight":
                return Check(Count.OnSight >= number);
            case "escorted":
                return Check(Count.Escorted >= number);
            case "fell":
                return Check(Count.Fell >= number, $"{PeaceMembers.Describe()}; {Count}");
            case "joined":
                return Check(Count.Joined >= number, $"{PeaceMembers.Describe()}; {Count}");
            case "send":
                return Check(Send(-1, hours) > 0, state);
            case "hit":
                // As a player's hit on the nearest one.
                var near = Tribes.NearPeople.Where(p => !p.Actor.IsDead()).Select(p => p.Actor).MinBy(p => Vector3.Distance(p.transform.position, me));
                if (near == null)
                    return "FAIL nobody is near";
                if (TribeById.TryGetValue(near.UniqueId, out var struck))
                    With(struck).BlowAt = float.MinValue;
                Hurt(near, "host");
                return $"PASS {near.TypeId} {near.UniqueId} was hit";
            case "enemy":
                return Enemy(me, here, hours, words.ElementAtOrDefault(1) != "calm");
            case "saved":
                Write();
                var saved = Worlds.Data.Parts[DataName];
                var again = new PeaceBook(tribes.Centres);
                return Check(again.Load(saved) && again.Save() == saved, $"{saved.Length} letters");
            default:
                return "FAIL core peace on, off, watch, unwatch, count, last, status, make hostile|wary|tolerated|friendly|allied, offer, is X, ally 95, respect 10, camphere, kept 1, quiet, spared, backedoff, warned, food, gift, forgiven, provoked, helped, hits, guards, send, call, called, plea, asked, attack, beat, late, helpedcamp, ignored, wear on, wear off, worn 1, onsight, escorted, lose, fell, joined, member, visit, hit, enemy, cloth 1, nocloth, icons camp, noicons, saved";
        }
    }

    /// <summary>The next spawned one belongs to the rivals: makes the furthest one near this player a stranger.</summary>
    private static string Enemy(Vector3 me, int here, float hours, bool angry)
    {
        var rival = _book.RivalOf(here);
        var chosen = People.Values.Where(k => Wild.HasBody(k.Actor, k.Id) && k.Tribe == here).MaxBy(k => Vector3.Distance(k.Position, me));
        if (rival < 0 || chosen == null)
            return "FAIL nobody at peace is near, or no rival";
        _book.Sent(chosen.Id, rival, hours + 1f);
        Tribes.Joins(chosen.Id, rival);
        People.Remove(chosen.Actor.Pointer);
        if (chosen.Anger is { } anger)
            anger._currentValue = angry ? 90f : 10f;
        return $"PASS {chosen.Name} is of the {Tribes.Book.NameOf(rival)} now";
    }
}
