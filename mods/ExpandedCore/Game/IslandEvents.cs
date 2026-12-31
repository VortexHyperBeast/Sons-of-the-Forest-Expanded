using Endnight.Utilities;
using Sons.Ai.Vail;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Now and then something happens on the island: lost supplies, a tribe's wish or a night siege. The host decides, one at a time, and keeps it in
/// the world. When and how much: <see cref="EventRules"/>, what it is worth: <see cref="EventLoot"/>. The siege: <see cref="EventSiege"/>, what every
/// player sees of it: <see cref="EventView"/>. Between two events only a clock is looked at.
/// </summary>
internal sealed class IslandEvents : IFeature
{
    /// <summary>What happens now, for everybody.</summary>
    internal const string SharedName = "event";
    internal const string UseName = "event-use", RestName = "event-rest";
    private const string DataName = "events";
    private const float LookEvery = 1f, WaitEvery = 5f, RaidLasts = 600f, NearCrate = 9f, AngerWithin = 45f;
    private const float FromCamps = 70f;

    private static readonly VailActorTypeId[] Kinds = Peace.GuardKinds;
    private static readonly Dictionary<string, RateLimit> Limits = new();
    /// <summary>Who already said what did not fit, of the last event.</summary>
    private static readonly HashSet<string> SaidRest = new();

    internal sealed class Counts
    {
        public int Won, Lost, Ignored, Came, Waves, Prizes, Rest;
        public override string ToString() => $"won {Won}, lost {Lost}, ignored {Ignored}, enemies came {Came}, waves {Waves}, prizes dropped {Prizes}, put on the ground {Rest}";
    }

    private static EventBook _book;
    private static WorldData _readFrom;
    private static Happening _notNow, _over;
    private static float _lastHours = -1f;
    private float _nextLook, _lookedAt;

    internal static Counts Count { get; private set; } = new();

    public string Name => "world events";
    public float Rest => EventView.Moves ? 0f : 0.1f;
    public string Doing { get; private set; } = "";
    private static bool Decides => Session.Ready && !BoltNetwork.isClient && PlayerView.IsThere;

    internal static EventRun Run => _book?.Run;
    /// <summary>A siege goes on: no raid of the game and no call for help on top of it.</summary>
    internal static bool Fights => _book?.Run is { What: Happening.Siege };

    public static void Init()
    {
        Session.OnRequest(UseName, (who, text) =>
        {
            if (Allowed(who))
                Use(who, text);
        });
        Session.OnRequest(RestName, (who, text) =>
        {
            if (Allowed(who))
                PutDown(who, text);
        });
        EventView.Init();
        Worlds.Saving += () =>
        {
            if (_book != null && _readFrom == Worlds.Data)
                Worlds.Data.Parts[DataName] = _book.Save();
        };
    }

    private static bool Allowed(string who)
    {
        if (!Limits.TryGetValue(who, out var limit))
            Limits[who] = limit = new RateLimit(4f, 1f);
        return limit.Allows(Time.realtimeSinceStartup);
    }

    public bool Prepare()
    {
        if (!Session.Ready || !PlayerView.MayPrepare)
            return false;
        if (!Server.IsDedicated)
            EventView.Prepare();
        if (BoltNetwork.isClient)
            return true;
        var world = VailWorldSimulation.Instance();
        var me = PlayerView.Here;
        // Everything whose first use is slow, with an event that does not take place.
        var run = new EventRun { What = Happening.Wish, Needs = { new Loot(1, 1), new Loot(2, 1) }, Enemies = { 0, 0 } };
        _ = (EventBook.Load(new EventBook { Run = run }.Save()), EventNews.Read(EventNews.Pack(run, "")), EventLoot.Rest(Happening.Supplies, run.Needs), EventLoot.Bring(run.Needs, run.Needs, out _));
        _ = (EventRules.Choose(new[] { Happening.Wish, Happening.Supplies }, Happening.Wish, 0f, 0f), world.TimeInHours, world.HourOfDay, world.DaysPassed, world.ShouldSpawnEnemies, Wild.PlayersOutside().Count, Wild.Ground(me, 12f));
        _ = (Where(Session.Myself), CampFor(), Hater(), Hostile(me));
        foreach (var what in new[] { Happening.Supplies, Happening.Siege })
        {
            foreach (var loot in EventLoot.Prize(what))
                _ = ItemTools.GetPickupPrefab(loot.Item);
        }

        return true;
    }

    public void Reset()
    {
        EventSiege.Reset();
        EventView.Reset();
        Limits.Clear();
        SaidRest.Clear();
        _book = null;
        _readFrom = null;
        (_notNow, _over) = (Happening.None, Happening.None);
        _lastHours = -1f;
        (_nextLook, _lookedAt) = (0f, 0f);
        Count = new Counts();
    }

    public void Update(float now)
    {
        if (!Session.Ready || !PlayerView.IsThere)
            return;
        if (!Server.IsDedicated)
        {
            Doing = "crate, prompt and map";
            EventView.Update(now);
        }


        if (now < _nextLook || !Decides || Time.timeScale == 0f)
            return;
        var passed = _lookedAt <= 0f ? 0f : Math.Min(now - _lookedAt, 10f);
        _lookedAt = now;
        if (_book == null || _readFrom != Worlds.Data)
        {
            Doing = "reading";
            _readFrom = Worlds.Data;
            _book = EventBook.Load(Worlds.Data.Parts.GetValueOrDefault(DataName));
            _lastHours = -1f;
            Publish();
        }

        var world = VailWorldSimulation.Instance();
        var hours = world.TimeInHours;
        var counts = _lastHours < 0f ? 0f : EventRules.Passed(hours - _lastHours, passed);
        _lastHours = hours;
        if (_book.Run is { } run)
        {
            _nextLook = now + LookEvery;
            Doing = run.What.ToString();
            Go(run, now, passed, counts);
        }
        else
        {
            _nextLook = now + WaitEvery;
            Doing = "waits";
            MayBegin(world, hours);
        }
    }

    // ---- the clock ----

    private static bool On(Happening what) => what switch
    {
        Happening.Supplies => Settings.EventSupplies.Value,
        Happening.Wish => Settings.EventWish.Value,
        Happening.Siege => Settings.EventSiege.Value,
        _ => false,
    };

    /// <summary>Something else that keeps the players busy goes on.</summary>
    private static bool Busy => (Tribes.RaidAt > 0f && Time.realtimeSinceStartup - Tribes.RaidAt < RaidLasts) || Peace.Book?.Plea != null || (Kidnapping.HasHim && !Kidnapping.Holds);

    private static void MayBegin(VailWorldSimulation world, float hours)
    {
        if (_book.Due < 0f)
            _book.Due = EventRules.First(world.DaysPassed, hours, UnityEngine.Random.value);
        if (hours < _book.Due || Busy || Wild.PlayersOutside().Count == 0)
            return;
        // Switched off while it waited for its evening.
        if (!On(_book.Chosen))
            _book.Chosen = Happening.None;
        if (_book.Chosen == Happening.None)
        {
            var able = new[] { Happening.Supplies, Happening.Wish, Happening.Siege }.Where(w => w != _notNow && On(w) && Able(w, world)).ToList();
            _notNow = Happening.None;
            _book.Chosen = EventRules.Choose(able, _book.Last, hours - _book.Due, UnityEngine.Random.value);
            if (_book.Chosen == Happening.None)
                return;
            _book.ChosenAt = hours;
            CoreLog.Info($"events: {_book.Chosen} is next, possible were {string.Join(", ", able)}");
        }

        if (Begin(_book.Chosen, false) != null && hours - _book.ChosenAt > EventRules.WaitsToBegin)
        {
            CoreLog.Info($"events: {_book.Chosen} could not begin, something else is chosen");
            (_notNow, _book.Chosen) = (_book.Chosen, Happening.None);
        }
    }

    private static bool Able(Happening what, VailWorldSimulation world) => what switch
    {
        Happening.Wish => CampFor() != null,
        Happening.Siege => world.ShouldSpawnEnemies && Hater() >= 0,
        _ => true,
    };

    /// <param name="test">Close by, whatever the time of day is.</param>
    /// <returns>Null when it began, otherwise why not.</returns>
    private static string Begin(Happening what, bool test)
    {
        var world = VailWorldSimulation.Instance();
        var run = new EventRun { What = what, Number = _book.Count + 1 };
        var players = Wild.PlayersOutside();
        if (players.Count == 0)
            return "nobody is outside";
        switch (what)
        {
            case Happening.Supplies:
                if (PlaceForCrate(players, test) is not { } place)
                    return "no place for the crate";
                (run.X, run.Z, run.Left) = (place.x, place.z, EventRules.SuppliesLast);
                run.Tribe = Hostile(place);
                break;
            case Happening.Wish:
                if (CampFor(test) is not { } camp)
                    return "no camp of a tribe that tolerates the players";
                if (BesideCamp(camp.Place) is not { } beside)
                    return "no room beside the camp";
                (run.X, run.Z, run.Tribe, run.Left) = (beside.x, beside.z, camp.Tribe, EventRules.WishLasts);
                run.Needs = WishList.Pick(PlayersHere, world.DaysPassed, UnityEngine.Random.value).Where(l => CartItems.Find(l.Item) != null).ToList();
                if (run.Needs.Count == 0)
                    return "the game does not know these things";
                break;
            default:
                if (EventSiege.Begin(run, players, test) is { } problem)
                    return problem;
                break;
        }

        _book.Count = run.Number;
        _book.Run = run;
        _book.Chosen = Happening.None;
        SaidRest.Clear();
        CoreLog.Info(FormattableString.Invariant($"events: {what} begins at {run.X:0} {run.Z:0}, tribe {run.Tribe}, needs {EventLoot.Pack(run.Needs)}"));
        Publish();
        if (what == Happening.Siege)
            EventSiege.Horn(run);
        return null;
    }

    internal static int PlayersHere => Math.Max(1, (Server.IsDedicated ? 0 : 1) + Session.Welcome.Count());

    /// <summary>Not beside a camp, or whoever lives there would be in the way.</summary>
    private static Vector3? PlaceForCrate(IReadOnlyList<Vector3> players, bool test)
    {
        var (least, most) = test ? (110f, 130f) : (EventRules.SuppliesNearest, EventRules.SuppliesFurthest);
        var player = players[UnityEngine.Random.Range(0, players.Count)];
        for (var i = 0; i < (test ? 20 : 8); i++)
        {
            if (Wild.OnRing(player, least, most) is { } place && players.All(p => Vector3.Distance(p, place) >= least * 0.8f) && (test || Tribes.Book == null || Tribes.Camps.All(c => Flat(c.Place, place) > FromCamps)))
                return place;
        }

        return null;
    }

    /// <summary>A camp in reach of a tribe that at least tolerates the players, one they know if there is one.</summary>
    private static (Vector3 Place, int Tribe)? CampFor(bool test = false)
    {
        if (Tribes.Book == null || Peace.Book is not { } book)
            return null;
        var (hours, players) = (Tribes.Hours, Wild.PlayersOutside());
        if (players.Count == 0)
            return null;
        if (test)
        {
            // As if they lived close by.
            for (var i = 0; i < 20; i++)
            {
                if (Wild.OnRing(players[0], 60f, 80f) is { } near)
                    return (near, Tribes.TribeHere(near)) is var made && book.BondOf(made.Item2, hours) >= Bond.Tolerated ? made : null;
            }

            return null;
        }

        var camps = Tribes.Camps.Select(c => (c.Place, Tribe: Tribes.TribeHere(c.Place), Away: players.Min(p => Flat(p, c.Place))))
            .Where(c => c.Away is >= EventRules.CampNearest and <= EventRules.CampFurthest && book.BondOf(c.Tribe, hours) >= Bond.Tolerated)
            .OrderBy(c => book.IsFound(c.Place.x, c.Place.z) ? 0 : 1).ThenBy(c => c.Away);
        foreach (var camp in camps.Take(6))
        {
            // Caves have camps too.
            if (Wild.Ground(camp.Place, 25f) is { } ground)
                return (ground, camp.Tribe);
        }

        return null;
    }

    private static Vector3? BesideCamp(Vector3 camp)
    {
        for (var i = 0; i < 10; i++)
        {
            if (Wild.OnRing(camp, 6f, 16f) is { } place)
                return place;
        }

        return Wild.Ground(camp, 25f);
    }

    /// <summary>The tribe that hates the players most and is at peace with nobody of them, -1 for none.</summary>
    internal static int Hater()
    {
        if (Tribes.Book is not { } book)
            return -1;
        return Enumerable.Range(0, book.Count).Where(t => !Peace.IsAtPeace(t)).Select(t => (Tribe: t, Hatred: Tribes.HatredOf(t))).Where(t => t.Hatred >= TribeRules.Matters)
            .OrderByDescending(t => t.Hatred).Select(t => t.Tribe).Append(-1).First();
    }

    /// <summary>The nearest tribe that is no friend, -1 when nobody is known.</summary>
    private static int Hostile(Vector3 place)
    {
        if (Tribes.Book == null)
            return -1;
        return Tribes.Camps.OrderBy(c => Flat(c.Place, place)).Select(c => Tribes.TribeHere(c.Place)).Where(t => !Peace.IsAtPeace(t)).Append(-1).First();
    }

    private static float Flat(Vector3 a, Vector3 b) => Tactics.Distance(a.x, a.z, b.x, b.z);

    // ---- while it happens ----

    private static void Go(EventRun run, float now, float seconds, float hours)
    {
        if (!On(run.What))
        {
            End(run, HappeningEnd.GoesOn, "");
            return;
        }

        var players = Places();
        if (run.What == Happening.Siege)
        {
            EventSiege.Go(run, now, seconds, players);
            return;
        }

        run.Left = Math.Max(0f, run.Left - hours);
        var crate = CrateOf(run);
        var nearest = players.Count == 0 ? float.MaxValue : players.Min(p => Vector3.Distance(p, crate));
        if (run.What == Happening.Supplies)
        {
            if (!run.Found && nearest < EventRules.FoundWithin)
            {
                run.Found = true;
                if (VailWorldSimulation.Instance().ShouldSpawnEnemies)
                    Send(run, crate, 5f, 16f, EventRules.Guards(players.Count(p => Vector3.Distance(p, crate) < 200f)), false);
                Publish();
            }

            foreach (var id in run.Enemies)
                Provoke(id, players);
            if (run.Left <= 0f && nearest > NearCrate * 3f)
                End(run, HappeningEnd.Ignored, "Somebody else took the lost supplies.");
            return;
        }

        if (Peace.Book is { } book && book.BondOf(run.Tribe, Tribes.Hours) < Bond.Tolerated)
        {
            End(run, HappeningEnd.Lost, $"{NameOf(run.Tribe)} wants nothing from you any more.");
        }
        else if (run.Left <= 0f)
        {
            var ally = Peace.Book is { } known && known.Ally == run.Tribe;
            if (ally)
                Peace.Did(run.Tribe, Deed.Refused);
            End(run, HappeningEnd.Ignored, $"{NameOf(run.Tribe)} did not get what it asked for.{(ally ? " Your allies trust you a little less." : "")}");
        }
    }

    /// <summary>Also when the tribes were switched off in the middle of it.</summary>
    internal static string NameOf(int tribe) => Tribes.Book == null || tribe < 0 ? "The tribe" : Peace.NameOf(tribe);

    internal static Vector3 CrateOf(EventRun run)
    {
        var place = new Vector3(run.X, 0f, run.Z);
        place.y = Endnight.Environment.TerrainUtilities.GetTerrainHeight(place);
        return place;
    }

    internal static List<Vector3> Places()
    {
        var places = new List<Vector3>();
        foreach (var location in PlayerLocation._players)
        {
            if (location != null && location.IsActive)
                places.Add(location.transform.position);
        }

        return places;
    }

    /// <summary>Enemies of this event around a place. They are of the event's tribe.</summary>
    /// <param name="hidden">Not before somebody's eyes, as long as there is another way.</param>
    internal static int Send(EventRun run, Vector3 to, float least, float most, int count, bool hidden, bool withBigOne = false)
    {
        var sent = 0;
        for (var i = 0; i < count * 6 && sent < count && run.Enemies.Count < EventRules.MostAlive; i++)
        {
            if (Wild.OnRing(to, least, most) is not { } place || (hidden && i < count * 4 && PlayerLocation.IsInPlayerView(place, 120f, 35f)))
                continue;
            var kind = withBigOne && sent == 0 ? VailActorTypeId.HeavyMale : Kinds[sent % Kinds.Length];
            if (Wild.Spawn(kind, place) is not { } data)
                break;
            data.SetDestination(to, false);
            if (run.Tribe >= 0 && Peace.Book != null)
                Peace.Joins(data.UniqueId, run.Tribe, Tribes.Hours + 48f);
            run.Enemies.Add(data.UniqueId);
            sent++;
        }

        Count.Came += sent;
        CoreLog.Info($"events: {sent} of {count} enemies are here");
        return sent;
    }

    /// <summary>Calm ones never attack by themselves.</summary>
    private static void Provoke(int id, IReadOnlyList<Vector3> players)
    {
        if (VailWorldSimulation.Instance().FindWorldActor(id) is not { } data || !data.IsLiving() || VailActorManager.FindActiveActor(data) is not { } body || body == null || Tribes.RunsHome(body))
            return;
        if (players.Any(p => Vector3.Distance(p, body.transform.position) < AngerWithin) && Wild.StatOf(body, "AngerStat") is { } anger && anger._currentValue < 70f)
            anger._currentValue = 70f;
    }

    // ---- what players do ----

    private static PlayerLocation Find(string who)
    {
        var key = who == Session.Myself ? Tribes.HostKey : Session.KeyOf(who);
        foreach (var location in PlayerLocation._players)
        {
            if (location != null && key != null && Tribes.KeyOf(location) == key)
                return location;
        }

        return null;
    }

    private static Vector3? Where(string who) => Find(who) is { } location ? location.transform.position : null;

    /// <summary>Somebody opens the supplies, or brings things for a wish. Nothing in the text is trusted.</summary>
    /// <param name="text">The number of the event, and what was brought.</param>
    internal static void Use(string who, string text)
    {
        var cells = (text ?? "").Split('|');
        var brought = EventLoot.Read(cells.ElementAtOrDefault(1));
        var run = Decides ? _book?.Run : null;
        if (run == null || run.What == Happening.Siege || cells[0] != run.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) || Where(who) is not { } place || Vector3.Distance(place, CrateOf(run)) > NearCrate)
        {
            if (brought.Count > 0)
                Session.Tell(who, EventView.BackName, EventLoot.Pack(brought));
            return;
        }

        if (run.What == Happening.Supplies)
        {
            if (run.Found)
                End(run, HappeningEnd.Won, "The lost supplies are yours!");
            return;
        }

        run.Needs = EventLoot.Bring(run.Needs, brought, out var over);
        if (over.Count > 0)
            Session.Tell(who, EventView.BackName, EventLoot.Pack(over));
        if (run.Needs.Count > 0)
        {
            Publish();
            return;
        }

        var tribe = run.Tribe;
        End(run, HappeningEnd.Won, $"{NameOf(tribe)} thanks you. They will not forget this.");
        if (Peace.Book != null)
            Peace.Did(tribe, Deed.Granted);
        Session.Tell(who, EventView.HintName, "");
    }

    /// <summary>What did not fit into somebody's bag, once for each event.</summary>
    internal static void PutDown(string who, string text)
    {
        if (!Decides || Where(who) is not { } place || !SaidRest.Add(who))
            return;
        Count.Rest += Drop(EventLoot.Rest(_over, EventLoot.Read(text)), place + Vector3.up * 1.2f, 0.7f);
    }

    /// <summary>Things on the ground, for everybody.</summary>
    private static int Drop(IEnumerable<Loot> things, Vector3 place, float around)
    {
        var dropped = 0;
        foreach (var loot in things)
        {
            var prefab = ItemTools.GetPickupPrefab(loot.Item);
            if (prefab == null)
            {
                CoreLog.Fail($"events: the game has nothing to lay down for item {loot.Item}");
                continue;
            }

            for (var i = 0; i < EventLoot.Pieces(loot); i++, dropped++)
            {
                var side = Quaternion.Euler(0f, dropped * 100f, 0f) * Vector3.forward * around;
                PrinterItems.Spawn(prefab.gameObject, place + side + Vector3.up * (0.08f * (dropped % 5)), Quaternion.identity);
            }
        }

        return dropped;
    }

    // ---- the end ----

    /// <param name="end"><see cref="HappeningEnd.GoesOn"/>: it was switched off, nobody gets or loses anything.</param>
    internal static void End(EventRun run, HappeningEnd end, string news)
    {
        var hours = VailWorldSimulation.Instance().TimeInHours;
        (_book.Run, _book.Chosen, _book.Last) = (null, Happening.None, run.What);
        _book.Due = hours + EventRules.Gap(UnityEngine.Random.value);
        _over = run.What;
        CoreLog.Info(FormattableString.Invariant($"events: {run.What} is over: {end}; the next one in {(_book.Due - hours) / 24f:0.0} days"));
        EventSiege.Reset();
        Publish();
        if (news != "")
            Everybody(EventView.SayName, news);
        if (end == HappeningEnd.Won)
        {
            Count.Won++;
            var place = CrateOf(run);
            // A siege has no crate: it lies before somebody who stood his ground.
            if (run.What == Happening.Siege && Places() is { Count: > 0 } players)
                place = players.MinBy(p => Vector3.Distance(p, place));
            Count.Prizes += Drop(EventLoot.Prize(run.What), place + Vector3.up * 1.1f, 1.3f);
            Everybody(EventView.LootName, ((int)run.What).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        else if (end == HappeningEnd.Ignored)
        {
            Count.Ignored++;
        }
        else if (end == HappeningEnd.Lost)
        {
            Count.Lost++;
        }

        // Those whom nobody sees go home. The others fight on or walk away.
        var world = VailWorldSimulation.Instance();
        foreach (var id in run.Enemies)
        {
            if (world.FindWorldActor(id) is { } data && data.IsLiving() && VailActorManager.FindActiveActor(data) == null)
                world.RemoveActor(data);
        }
    }

    /// <summary>To every player, now.</summary>
    internal static void Everybody(string name, string text)
    {
        CoreLog.Info($"events: {name}: {text}");
        Session.Tell(Session.Myself, name, text);
        foreach (var (who, _) in Session.Welcome.ToList())
            Session.Tell(who, name, text);
    }

    internal static void Publish()
    {
        var run = _book?.Run;
        Session.State.Set(SharedName, run == null ? "" : EventNews.Pack(run, run.Tribe >= 0 && Tribes.Book is { } book ? book.NameOf(run.Tribe) : ""));
    }

    // ---- tests ----

    private static string Describe()
    {
        var hours = VailWorldSimulation.Instance().TimeInHours;
        var run = _book.Run;
        return run == null
            ? FormattableString.Invariant($"nothing happens, the next one in {(_book.Due - hours) / 24f:0.0} days, chosen {_book.Chosen}, last {_book.Last}, busy {Busy}, a camp for a wish {CampFor() != null}, a tribe that hates {Hater()}; {Count}")
            : FormattableString.Invariant($"{run.What} number {run.Number} at {run.X:0} {run.Z:0}, tribe {run.Tribe}, left {run.Left:0.0}, waves {run.Waves}, found {run.Found}, enemies {EventSiege.Standing(run, Places()).Count} of {run.Enemies.Count}, needs {EventLoot.Pack(run.Needs)}; {Count}");
    }

    private static int Beat(VailWorldSimulation world)
    {
        var beaten = 0;
        foreach (var id in _book.Run?.Enemies ?? new List<int>())
        {
            if (world.FindWorldActor(id) is not { } data || !data.IsLiving() || VailActorManager.FindActiveActor(data) is not { } body || body == null)
                continue;
            body.DamageActor(9999f, false);
            beaten++;
        }

        return beaten;
    }

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // What works on a guest too.
        if (EventView.Test(words) is { } seen)
            return seen;
        if (BoltNetwork.isClient)
            return "FAIL only the host knows";
        if (words.FirstOrDefault() is "on" or "off")
        {
            Settings.EventSupplies.Value = Settings.EventWish.Value = Settings.EventSiege.Value = words[0] == "on";
            return $"PASS world events {words[0]}";
        }

        if (_book == null || !Decides)
            return $"FAIL not ready: connection {Session.Ready}";
        var number = words.Length > 1 && int.TryParse(words[1], out var n) ? n : 1;
        var world = VailWorldSimulation.Instance();
        string Check(bool good) => $"{(good ? "PASS" : "FAIL")} {Describe()}";
        switch (words.FirstOrDefault())
        {
            case "status":
                return $"INFO {Describe()}";
            case "count":
                Count = new Counts();
                EventView.Got.Clear();
                return "PASS counted from now on";
            // In a new world: a whole number of days that is allowed, and nothing before that.
            case "clock":
                return Check(_book.Run == null && _book.Due > world.TimeInHours && _book.Due - world.TimeInHours <= EventRules.MostDays * 24f + 1f);
            // Only the waiting is over. What comes is chosen as always.
            case "due":
                _book.Due = world.TimeInHours - 0.1f;
                return Check(true);
            case "start" when words.Length == 2 && Enum.TryParse<Happening>(words[1], true, out var what) && what != Happening.None && Enum.IsDefined(what):
                if (_book.Run is { } old)
                    End(old, HappeningEnd.GoesOn, "");
                if (what == Happening.Siege && Hater() < 0)
                    return "FAIL no tribe hates the players: core tribes force hateful";
                return Begin(what, true) is { } problem ? $"FAIL {problem}" : $"PASS {Describe()}";
            case "none":
                return Check(_book.Run == null);
            case "any":
                return Check(_book.Run != null);
            case "is" when words.Length == 2 && Enum.TryParse<Happening>(words[1], true, out var wanted):
                return Check(_book.Run?.What == wanted);
            case "found":
                return Check(_book.Run is { Found: true });
            case "came":
                return Check(Count.Came >= number);
            case "waves":
                return Check(Count.Waves >= number);
            case "standing":
                return Check(_book.Run != null && EventSiege.Standing(_book.Run, Places()).Count >= number);
            // Close enough to fight: they came by themselves.
            case "near":
                var me = LocalPlayer.Transform.position;
                var close = (_book.Run?.Enemies ?? new List<int>()).Count(id => world.FindWorldActor(id) is { } data && data.IsLiving() && VailActorManager.FindActiveActor(data) is { } body && body != null && Vector3.Distance(body.transform.position, me) < 30f);
                return $"{(close >= number ? "PASS" : "FAIL")} {close} within 30 m; {Describe()}";
            case "cleared":
                Beat(world);
                return Check(Count.Waves >= EventRules.Waves && (_book.Run == null || EventSiege.Standing(_book.Run, Places()).Count == 0));
            case "leave" when _book.Run is { } left:
                return Wild.PutPlayer(CrateOf(left), EventRules.LeavesBase + 60f);
            case "won":
                return Check(Count.Won >= number);
            case "lost":
                return Check(Count.Lost >= number);
            case "ignored":
                return Check(Count.Ignored >= number);
            case "prizes":
                return Check(Count.Prizes >= number);
            case "ground":
                return Check(Count.Rest >= number);
            case "late" when _book.Run != null:
                _book.Run.Left = 0.001f;
                return Check(true);
            case "go" when _book.Run is { What: not Happening.Siege } run:
                // Beside the crate, as after a walk.
                var crate = CrateOf(run);
                if (words.Length > 1 && number > 5)
                    return Wild.PutPlayer(crate, number);
                if (Wild.Ground(crate + Vector3.forward * (words.Length > 1 ? number : 2f), 3f) is not { } beside)
                    return "FAIL no ground beside the crate";
                LocalPlayer.Transform.position = beside + Vector3.up * 0.7f;
                return FormattableString.Invariant($"PASS {Vector3.Distance(beside, crate):0.0} m from the crate");
            case "bring" when _book.Run is { What: Happening.Wish } wish:
                // Into this player's bag, what the tribe wants.
                foreach (var loot in wish.Needs)
                    CartItems.Add(Cart.Key(loot.Item), Math.Min(loot.Count, words.Length > 1 ? number : loot.Count));
                return $"PASS {EventLoot.Pack(wish.Needs)}";
            case "beat":
                var beaten = Beat(world);
                return $"{(beaten > 0 ? "PASS" : "FAIL")} {beaten} enemies beaten";
            // The event goes through the text in the save and comes back.
            case "saved":
                var saved = _book.Save();
                _book = EventBook.Load(saved);
                return Check(_book.Save() == saved);
            default:
                return "FAIL core events on, off, status, count, clock, due, start supplies|wish|siege, none, any, is X, found, came N, standing N, waves N, won, lost, ignored, prizes N, ground N, late, go [N], bring [N], near N, beat, cleared, leave, saved, " + EventView.Words;
        }
    }
}
