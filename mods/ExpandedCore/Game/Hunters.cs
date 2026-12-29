using Sons.Ai.Vail;
using Sons.StatSystem;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Cannibals look for a player they lost, answer what the players always do, and find ways around obstacles.
/// Works together with <see cref="Cannibals"/>, which knows who fights whom, and goes by its setting. The rules are in <see cref="HunterRules"/>.
/// </summary>
internal sealed class Hunters : IFeature
{
    private const string DataName = "hunters";
    private const float LooksEvery = 0.5f;
    private const float KeepsFor = 15f; // Seconds somebody who left the fight may still go to look.
    private const float Near = 45f;
    private const float NearEnough = 10f; // The way ends there: he looks around from there.
    private const float ToldAgain = 1.5f;
    private const float DetourFor = 5f;
    private const float HidesAgain = 14f;
    private const int HidingAtOnce = 2;
    private const float InReach = 4.5f;
    private const int MostLines = 60;

    private enum Kind
    {
        Searches,
        Hides,
        GoesAround,
    }

    /// <summary>Somebody who is led for some seconds.</summary>
    private sealed class Errand
    {
        public VailActor Actor;
        public int Id;
        public Kind Kind;
        public Queue<Vector3> Points = new();
        public Vector3 To;
        public float Until;
        public float GivesUp, ToldAt;
        public float ThereSince = -1f;
        public bool Over;
    }

    /// <summary>What is known about one of them over a longer time.</summary>
    private sealed class Known
    {
        public VailActor Actor;
        public float SeenAt;
        public readonly Headway Way = new();
        public float HidesNext;
        public Stat Energy;
    }

    private static readonly SafeMode Safe = new();
    private static readonly Dictionary<IntPtr, Errand> Errands = new();
    private static readonly Dictionary<int, Known> People = new();
    private static readonly Dictionary<int, float> Looked = new(); // Player, and the time of the loss.
    private static readonly Queue<string> Lines = new();
    private static HabitBook _book = new();
    private static WorldData _readFrom;
    private static bool _watching, _blocked;
    private static string _noSearch = "-", _noHiding = "-"; // Why nobody did it last time.

    private float _nextLook;

    public string Name => "hunters";
    public float Rest => 0.1f;
    public string Doing { get; private set; } = "";
    private static bool Usable => !Safe.Off && Cannibals.Level != Cunning.Off && Session.Ready && !BoltNetwork.isClient;

    public bool Prepare()
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld)
            return false;
        if (BoltNetwork.isClient)
            return true;
        foreach (var (x, z) in HunterRules.Points(0f, 0f, 1f, 0f, 1).Append(HunterRules.Around(0f, 0f, 5f, 5f, true)).Append(HunterRules.Behind(1f, 1f, 0f, 0f)))
            _ = x + z;
        _ = TreeNear(LocalPlayer.Transform.position, 5f);
        var book = new HabitBook();
        book.Saw(1, Habit.UpClose, 0f);
        _ = (HabitBook.Read(book.ToString()).Expects(1, 1f), new Headway().IsStuck(0f, 0f, true, 0f));
        return true;
    }

    public void Reset()
    {
        Safe.Reset();
        Stop();
        People.Clear();
        Looked.Clear();
        Lines.Clear();
        _book = new HabitBook();
        _readFrom = null;
        _watching = _blocked = false;
        _nextLook = 0f;
        Count.Reset();
    }

    private static void Stop()
    {
        foreach (var body in Errands.Keys)
            Creatures.Free(body);
        Errands.Clear();
    }

    public void Update(float now)
    {
        if (now < _nextLook)
            return;
        _nextLook = now + LooksEvery;
        if (!Usable || !LocalPlayer.IsInWorld || Time.timeScale == 0f)
        {
            if (Errands.Count > 0)
                Stop();
            return;
        }

        if (_readFrom != Worlds.Data)
        {
            _readFrom = Worlds.Data;
            _book = HabitBook.Read(Worlds.Data.Parts.GetValueOrDefault(DataName));
        }

        if (_book.Changed)
        {
            _book.Changed = false;
            Worlds.Data.Parts[DataName] = _book.ToString();
        }

        if (Cannibals.Members.Count == 0 && Errands.Count == 0 && People.Count == 0)
            return;
        Doing = "who is there";
        Meet(now);
        Doing = "leads some";
        foreach (var errand in Errands.Values.ToList())
            Lead(errand, now);
        Doing = "lost players";
        Lost(now);
        Doing = "ways";
        Ways(now);
        Doing = "habits";
        Answer(now);
    }

    private static void Meet(float now)
    {
        foreach (var member in Cannibals.Members.Values)
        {
            if (!People.TryGetValue(member.Id, out var known) || known.Actor == null || known.Actor.Pointer != member.Actor.Pointer)
                People[member.Id] = known = new Known { Actor = member.Actor, Energy = Wild.StatOf(member.Actor, "EnergyStat") };
            known.SeenAt = now;
        }

        foreach (var gone in People.Where(p => now - p.Value.SeenAt > KeepsFor || !Wild.HasBody(p.Value.Actor, p.Key)).Select(p => p.Key).ToList())
            People.Remove(gone);
    }

    /// <summary>Nobody else leads him, and he can walk now.</summary>
    private static bool IsFree(VailActor actor, int id) =>
        Wild.HasBody(actor, id) && !actor.IsDead() && !Creatures.Holds(actor) && !Cannibals.Busy(actor) && !Cannibals.FetchesHelp(actor) && !Tribes.RunsHome(actor) && !Peace.IsCalm(actor);

    // ---- searching ----

    private static void Lost(float now)
    {
        foreach (var player in Cannibals.Players)
        {
            // Not later: by then they ran up to a player they cannot know about.
            var since = now - (player.KnownUntil - Cannibals.KnownFor);
            if (player.KnownUntil <= 0f || since < HunterRules.LooksAfter || since > 14f || Looked.GetValueOrDefault(player.Id) == player.KnownUntil)
                continue;
            // In a cave the ways are others, the game's own search has to do.
            if (player.Down || player.Location == null || player.Location.AreaMask != 0 || player.LastSeen == Vector3.zero)
                continue;
            var last = player.LastSeen;
            var searchers = People.Where(p => IsFree(p.Value.Actor, p.Key) && Vector3.Distance(p.Value.Actor.transform.position, last) < Near && Cannibals.Members.GetValueOrDefault(p.Value.Actor.Pointer) is not { Knows: true })
                .OrderBy(p => Vector3.Distance(p.Value.Actor.transform.position, last)).Take(HunterRules.Searchers(Cannibals.Level)).ToList();
            for (var i = 0; i < searchers.Count; i++)
            {
                var points = HunterRules.Points(last.x, last.z, player.Heading.x, player.Heading.z, i).Select(p => Wild.Ground(new Vector3(p.X, last.y, p.Z), 8f)).Where(p => p != null).Select(p => p.Value).ToList();
                if (points.Count > 0)
                    Send(searchers[i].Value.Actor, searchers[i].Key, Kind.Searches, points, HunterRules.SearchesFor, now);
            }

            if (searchers.Count == 0)
            {
                _noSearch = $"at {DateTime.Now:HH:mm:ss} {People.Count} known, near {People.Values.Count(p => Vector3.Distance(p.Actor.transform.position, last) < Near)}, free {People.Count(p => IsFree(p.Value.Actor, p.Key))}, know where a player is {Cannibals.Members.Values.Count(m => m.Knows)}";
                continue;
            }

            Looked[player.Id] = player.KnownUntil;
            Count.Searches++;
            Note(FormattableString.Invariant($"{searchers.Count} look for a player, last seen at {last.x:0} {last.z:0}"));
        }
    }

    private static void Send(VailActor actor, int id, Kind kind, IEnumerable<Vector3> points, float time, float now)
    {
        var errand = new Errand { Actor = actor, Id = id, Kind = kind, Points = new Queue<Vector3>(points), Until = now + time };
        Errands[actor.Pointer] = errand;
        Creatures.Hold(actor, May);
        Next(errand, now);
    }

    private static void Next(Errand errand, float now)
    {
        if (!errand.Points.TryDequeue(out var to))
        {
            errand.Over = true;
            return;
        }

        var place = errand.Actor.transform.position;
        (errand.To, errand.GivesUp, errand.ThereSince) = (to, now + HunterRules.TimeFor(Tactics.Distance(place.x, place.z, to.x, to.z), Pace(errand)), -1f);
        Goes(errand, now);
    }

    private static void Goes(Errand errand, float now)
    {
        errand.ToldAt = now;
        Creatures.Walk(errand.Actor, errand.To, Pace(errand), 1f, "hunters");
    }

    private static float Pace(Errand errand) => errand.Kind == Kind.Searches ? 3.5f : 5.5f;

    /// <summary>He is led, but whoever sees a player or hears something goes for it.</summary>
    private static bool May(VailActor actor, Group group, Thought thought)
    {
        if (!Errands.TryGetValue(actor.Pointer, out var errand) || errand.Over || Creatures.IsUrgent(group))
            return true;
        var player = Creatures.About is { } about && Tribes.IsPlayer(about.Pointer);
        var move = Cannibals.MoveOf(actor, thought);
        // The game's own mind still knows where the player is, he does not.
        var found = errand.Kind switch
        {
            Kind.Searches => (player && move != Move.Other && Finds(actor)) || (group._name ?? "").Contains("Noise"),
            _ => player && move == Move.Attack && NearestPlayer(actor.transform.position) < InReach,
        };
        if (!found)
            return Creatures.Refuse(actor, group, 1f);
        if (errand.Kind == Kind.Searches)
            Count.Found++;
        errand.Over = true;
        return true;
    }

    private static bool Finds(VailActor actor) => Cannibals.Players.Any(p => !p.Down && Cannibals.Notices(actor, p, HunterRules.Finds));

    private static float NearestPlayer(Vector3 place) => Cannibals.Players.Where(p => !p.Down).Select(p => Vector3.Distance(p.Position, place)).DefaultIfEmpty(999f).Min();

    private static void Lead(Errand errand, float now)
    {
        var actor = errand.Actor;
        if (errand.Over || now > errand.Until || !Wild.HasBody(actor, errand.Id) || actor.IsDead() || actor.IsDying() || Tribes.RunsHome(actor) || Peace.IsCalm(actor))
        {
            End(errand);
            return;
        }

        if (Cannibals.Busy(actor))
            return;
        if (errand.Kind == Kind.Searches && Finds(actor))
        {
            Count.Found++;
            End(errand);
            return;
        }

        if (errand.ThereSince < 0f)
        {
            var place = actor.transform.position;
            var left = Tactics.Distance(place.x, place.z, errand.To.x, errand.To.z);
            if (left < HunterRules.Arrived || (errand.Kind == Kind.Searches && left < NearEnough && Creatures.EndsShort(actor) != null))
            {
                errand.ThereSince = now;
                Count.Arrives(errand.Kind);
            }
            else if (now > errand.GivesUp)
            {
                Note(FormattableString.Invariant($"{actor.TypeId} {errand.Id} {errand.Kind}, does not get there, {left:0.0} m left, {Creatures.WhyNot(actor)}"));
                Next(errand, now);
            }
            else if (now - errand.ToldAt > ToldAgain && Creatures.Stands(actor))
                Goes(errand, now); // The second and third time his way is looked for differently.
            return;
        }

        var stays = errand.Kind switch { Kind.Searches => HunterRules.LooksFor, Kind.Hides => HunterRules.HidesFor, _ => 0f };
        if (now - errand.ThereSince >= stays || (errand.Kind == Kind.Hides && NearestPlayer(actor.transform.position) < InReach * 1.5f))
            Next(errand, now);
    }

    private static void End(Errand errand)
    {
        foreach (var body in Errands.Where(e => ReferenceEquals(e.Value, errand)).Select(e => e.Key).ToList())
        {
            Errands.Remove(body);
            Creatures.Free(body);
        }
    }

    // ---- ways ----

    private static void Ways(float now)
    {
        foreach (var member in Cannibals.Members.Values.ToList())
        {
            if (!People.TryGetValue(member.Id, out var known) || member.Role == Role.Retreat)
                continue;
            var target = Cannibals.Players.FirstOrDefault(p => p.Id == (member.Goes != 0 ? member.Goes : member.Target));
            var place = member.Actor == null ? Vector3.zero : member.Actor.transform.position;
            var wants = target != null && member.Doing is Move.Attack or Move.Charge or Move.Closer && target != null && Vector3.Distance(place, target.Position) > InReach && IsFree(member.Actor, member.Id);
            var stuck = known.Way.IsStuck(place.x, place.z, wants, now);
            if (_blocked && wants)
                (stuck, _blocked) = (true, false);
            if (!stuck)
                continue;
            Count.Stuck++;
            FindWay(member, target.Position, place, now);
        }
    }

    private static void FindWay(Cannibals.Member member, Vector3 player, Vector3 place, float now)
    {
        var towards = (player - place).normalized;
        if (Wild.AreaAt(place) != Wild.AreaAt(player) && Homestead.WeakestWall(place + towards * 3f + Vector3.up, 6f) is { } wall && AttackWall(member.Actor, wall.Piece))
        {
            Count.Walls++;
            Note($"{member.Name} finds no way and goes for a wall");
            return;
        }

        var left = UnityEngine.Random.value < 0.5f;
        for (var side = 0; side < 2; side++, left = !left)
        {
            var (x, z) = HunterRules.Around(place.x, place.z, player.x, player.z, left);
            if (Wild.Ground(new Vector3(x, place.y, z), 4f) is not { } to || Wild.AreaAt(to) != Wild.AreaAt(place))
                continue;
            Send(member.Actor, member.Id, Kind.GoesAround, new[] { to }, DetourFor, now);
            Count.Detours++;
            Note($"{member.Name} is stuck and goes around");
            return;
        }
    }

    /// <summary>The game's own thing to attack; with it in reach his own reaction does the rest.</summary>
    internal static bool AttackWall(VailActor actor, Construction.Structure wall)
    {
        var manager = VailActorManager._instance;
        if (manager == null || wall == null)
            return false;
        var from = actor.transform.position + Vector3.up;
        var collider = wall.GetComponentInChildren<Collider>();
        var at = collider == null ? wall.transform.position : collider.bounds.ClosestPoint(from);
        Orders.Told(actor, "hunters", "attack a wall");
        manager.NewAttackStructureStimuli(actor, at, wall.transform);
        return true;
    }

    // ---- habits ----

    /// <summary>Somebody of this tribe saw how a friend was killed.</summary>
    internal static void Saw(int tribe, Habit how)
    {
        if (!Usable)
            return;
        var before = _book.Expects(tribe, Tribes.Hours);
        _book.Saw(tribe, how, Tribes.Hours);
        if (_book.Expects(tribe, Tribes.Hours) is var after && after != before)
            Note($"tribe {tribe} expects {after} now");
    }

    internal static Habit Expects(int tribe) => Usable && Tribes.Book != null ? _book.Expects(tribe, Tribes.Hours) : Habit.None;

    private static void Answer(float now)
    {
        if (Tribes.Book == null)
            return;
        var (waiting, close, bare) = (0, 0, 0);
        foreach (var member in Cannibals.Members.Values.ToList())
        {
            if (!People.TryGetValue(member.Id, out var known) || Expects(Tribes.TribeOf(member.Id)) is not (var expects and not Habit.None))
                continue;
            if (expects == Habit.UpClose)
            {
                // Dodging and blocking cost them energy, they save it for that.
                if (member.Role is Role.Attack or Role.Return && known.Energy is { } energy && energy._currentValue < 45f)
                {
                    energy._currentValue = 45f;
                    Count.Dodges++;
                }

                continue;
            }

            if (expects != Habit.FromAfar || member.Role is not (Role.Flank or Role.Distract))
                continue;
            waiting++;
            if (now < known.HidesNext || Errands.Values.Count(e => e.Kind == Kind.Hides) >= HidingAtOnce || !IsFree(member.Actor, member.Id))
                continue;
            var place = member.Actor.transform.position;
            if (Cannibals.Players.FirstOrDefault(p => p.Id == member.Target) is not { } player || Vector3.Distance(player.Position, place) < HunterRules.HidesFrom)
            {
                close++;
                continue;
            }

            known.HidesNext = now + HidesAgain;
            if (TreeNear(place, HunterRules.CoverWithin) is not { } tree)
            {
                bare++;
                continue;
            }

            var (x, z) = HunterRules.Behind(tree.x, tree.z, player.Position.x, player.Position.z);
            if (Wild.Ground(new Vector3(x, place.y, z), 3f) is not { } cover)
                continue;
            Send(member.Actor, member.Id, Kind.Hides, new[] { cover }, HunterRules.HidesFor + 4f, now);
            Count.Hides++;
            Note($"{member.Name} hides behind a tree");
        }

        if (waiting > 0 || Cannibals.Members.Count > 0)
            _noHiding = $"{Cannibals.Members.Count} in the fight, {waiting} wait and expect shots, {close} of them too close, {bare} without a tree";
    }

    private static Vector3? TreeNear(Vector3 place, float within)
    {
        if (!Sons.TerrainDetail.TreeManager.TryGetInstance(out var trees) || trees == null)
            return null;
        var near = new Il2CppSystem.Collections.Generic.List<Sons.TerrainDetail.WorldObjectLocator>();
        trees.GetTreesInSphere(near, place, within);
        Vector3? best = null;
        for (var i = 0; i < near.Count; i++)
        {
            if (near[i] == null)
                continue;
            var tree = near[i]._position;
            if (best == null || Vector3.Distance(tree, place) < Vector3.Distance(best.Value, place))
                best = tree;
        }

        return best;
    }

    // ---- tests ----

    private static class Count
    {
        public static int Searches, Points, Found, Stuck, Detours, Walls, Hides, Dodges, Hid, Passed;

        public static void Arrives(Kind kind)
        {
            Points += kind == Kind.Searches ? 1 : 0;
            Hid += kind == Kind.Hides ? 1 : 0;
            Passed += kind == Kind.GoesAround ? 1 : 0;
        }

        public static void Reset() => Hid = Passed = Searches = Points = Found = Stuck = Detours = Walls = Hides = Dodges = 0;

        public static string Text => $"searches {Searches}, places looked at {Points}, found again {Found}, stuck {Stuck}, ways around {Detours} and {Passed} got there, walls {Walls}, went to hide {Hides} and {Hid} got there, energy saved {Dodges}";
    }

    private static void Note(string text)
    {
        if (!_watching)
            return;
        CoreLog.Info($"hunters: {text}");
        Lines.Enqueue(text);
        if (Lines.Count > MostLines)
            Lines.Dequeue();
    }

    public static string Test(string text)
    {
        if (BoltNetwork.isClient)
            return "FAIL only the host knows";
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var here = Tribes.TribeHere(LocalPlayer.Transform.position);
        var state = $"{Cannibals.Level}, tribe here {here} expects {Expects(here)}, led now {Errands.Count}, {Count.Text}; last without a searcher: {_noSearch}; hiding: {_noHiding}";
        string AtLeast(int count) => $"{(count >= (words.Length > 1 && int.TryParse(words[1], out var least) ? least : 1) ? "PASS" : "FAIL")} {state}";
        switch (words.FirstOrDefault())
        {
            case null or "status":
                return $"INFO {state}";
            case "watch":
                _watching = true;
                Lines.Clear();
                Count.Reset();
                return Usable ? "PASS what they do is in the log now" : $"FAIL cannibals {Cannibals.Level}, too many errors {Safe.Off}";
            case "last":
                return $"INFO {string.Join(" | ", Lines.TakeLast(6))}";
            case "learn" when words.Length == 3 && Enum.TryParse<Habit>(words[1], true, out var habit) && int.TryParse(words[2], out var times):
                if (Tribes.Book == null)
                    return "FAIL there are no tribes";
                for (var i = 0; i < times; i++)
                    for (var tribe = 0; tribe < Tribes.Book.Count; tribe++)
                        _book.Saw(tribe, habit, Tribes.Hours);
                return $"PASS all tribes saw {habit} {times} times";
            case "forget":
                (_book, _readFrom) = (new HabitBook { Changed = true }, Worlds.Data);
                return "PASS the tribes know nothing about the players' habits";
            case "expects" when words.Length == 2 && Enum.TryParse<Habit>(words[1], true, out var wanted):
                return $"{(Expects(here) == wanted ? "PASS" : "FAIL")} {state}";
            case "block":
                _blocked = true;
                return "PASS the next one who comes closer is taken for stuck";
            case "away":
                return Wild.PutPlayer(LocalPlayer.Transform.position, 54f);
            case "tired":
                var tired = 0;
                foreach (var person in People.Values)
                {
                    if (person.Energy is not { } energy)
                        continue;
                    energy._currentValue = 10f;
                    tired++;
                }

                return $"{(tired > 0 ? "PASS" : "FAIL")} {tired} of {People.Count} are tired now{(tired == 0 && People.Count > 0 ? $", their stats: {Wild.StatNames(People.Values.First().Actor)}" : "")}";
            case "searches":
                return AtLeast(Count.Searches);
            case "points":
                return AtLeast(Count.Points);
            case "found":
                return AtLeast(Count.Found);
            case "around":
                return AtLeast(Count.Detours + Count.Walls);
            case "walls":
                return AtLeast(Count.Walls);
            case "hides":
                return AtLeast(Count.Hides);
            case "hid":
                return AtLeast(Count.Hid);
            case "dodges":
                return AtLeast(Count.Dodges);
            default:
                return "FAIL core hunters status, watch, last, learn fromafar 4, forget, expects fromafar, block, tired, away, searches, points 2, found, around, walls, hides, hid, dodges";
        }
    }
}
