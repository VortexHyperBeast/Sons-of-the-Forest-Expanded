using Sons.Ai.Vail;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// The people who trade for their tribe, on the host. In a friendly camp the nearest one does it, or somebody comes out of the wood;
/// every few days one visits the players. He stands still in front of a player and otherwise lives as in the game.
/// </summary>
internal static class Traders
{
    private const float FindsCamp = 40f, AtCamp = 40f, OneCamp = 60f;
    private const float CampIsLeft = 90f;
    private const float NobodyFor = 8f;
    private const float Comes = 4f; // Closer he does not come.
    private const float SeesAtCamp = 20f, SeesWhenSent = 60f; // Who was sent starts up to 45 m away and has to come.
    private const float Walks = 1.8f;
    private const float WalkEvery = 4f, GoalEvery = 20f;
    private const float DealWithin = 12f;
    private const string Us = "trading";

    /// <summary>What a trader does right now.</summary>
    private sealed class State
    {
        public VailActor Body;
        public bool Held;
        public bool Open;
        public Vector3 Place;
        public float NextWalk;
        public float NextGoal;
        public Vector3? Goal;
    }

    private static readonly Dictionary<int, State> States = new();
    private static readonly Dictionary<int, float> EmptySince = new();

    /// <summary>For tests.</summary>
    public static int Visits { get; private set; }

    public static void Reset()
    {
        foreach (var state in States.Values)
            LetGo(state);
        States.Clear();
        EmptySince.Clear();
        Visits = 0;
    }

    private static List<Dealer> All => Trading.Book.Dealers;

    // ---- once a second ----

    public static void Update(float now, float hours)
    {
        var players = Tribes.PlayerPlaces;
        for (var i = All.Count - 1; i >= 0; i--)
        {
            var dealer = All[i];
            if (Keep(dealer, players, now, hours) is { } kept)
            {
                if (kept != dealer)
                    Change(i, kept);
                continue;
            }

            if (States.Remove(dealer.Id, out var state))
                LetGo(state);
            All.RemoveAt(i);
            Trading.Changed();
        }
    }

    private static void Change(int at, Dealer dealer)
    {
        All[at] = dealer;
        Trading.Changed();
    }

    /// <returns>Null when he trades no more and nothing is left to do.</returns>
    private static Dealer Keep(Dealer dealer, IReadOnlyList<Vector3> players, float now, float hours)
    {
        var world = VailWorldSimulation.Instance();
        if (world.FindWorldActor(dealer.Id) is not { } data || !data.IsLiving())
            return null;
        if (!States.TryGetValue(dealer.Id, out var state))
            States[dealer.Id] = state = new State();
        var body = VailActorManager.FindActiveActor(data);
        if (state.Body != null && (body == null || body.Pointer != state.Body.Pointer))
            LetGo(state);
        state.Body = body;
        state.Place = body != null ? body.transform.position : data.Position();
        var distance = float.MaxValue;
        var player = Vector3.zero;
        foreach (var place in players)
        {
            if (Vector3.Distance(place, state.Place) is var far && far < distance)
                (distance, player) = (far, place);
        }

        if (hours < dealer.Until && (Peace.Book.BondOf(dealer.Tribe, hours) < Bond.Friendly || (!dealer.Visits && distance > CampIsLeft)))
            dealer = dealer with { Until = hours };
        if (hours >= dealer.Until)
        {
            LetGo(state);
            state.Open = false;
            if (!dealer.Sent)
                return null;
            // Not before somebody's eyes.
            if (body != null)
                return dealer;
            world.RemoveActor(data);
            return null;
        }

        if (body == null)
        {
            state.Open = false;
            if (dealer.Visits && now >= state.NextGoal && players.Count > 0)
            {
                state.NextGoal = now + GoalEvery;
                data.SetDestination(player, false);
            }

            return dealer;
        }

        // In a fight he does as all others do.
        var friend = Peace.FriendOf(dealer.Id);
        var fights = Cannibals.Busy(body) || (friend == null ? body.IsInCombatAwareState() : friend.Helps || !Peace.IsCalm(body));
        // Further away Peace does not know him yet, but he walks on.
        state.Open = friend != null && !fights;
        if (fights || (!dealer.Visits && distance > (dealer.Sent ? SeesWhenSent : SeesAtCamp)))
        {
            LetGo(state);
            return dealer;
        }

        Hold(state);
        if (distance > Comes && now >= state.NextWalk)
        {
            state.NextWalk = now + WalkEvery;
            // Who is on his way goes on, unless the player went somewhere else.
            var goal = Wild.WayTo(state.Place, player);
            var walks = !Creatures.Stands(body);
            if (!walks || state.Goal is not { } old || Vector3.Distance(old, goal) > 2f)
                Creatures.Walk(body, goal, Walks, Comes - 1f, Us);
            state.Goal = goal;
        }

        return dealer;
    }

    /// <summary>He begins nothing of his own, except being hit, falling and dying.</summary>
    private static void Hold(State state)
    {
        if (state.Held || Creatures.Holds(state.Body))
            return;
        state.Held = true;
        Creatures.Hold(state.Body, (actor, group, _) => Creatures.IsUrgent(group) || Creatures.Refuse(actor, group, 1.5f));
    }

    private static void LetGo(State state)
    {
        if (state.Held && state.Body is not null)
            Creatures.Free(state.Body.Pointer);
        state.Held = false;
    }

    // ---- who trades ----

    /// <summary>In a camp of friends there is always somebody to trade with.</summary>
    public static void AtCamps(float now, float hours)
    {
        var players = Tribes.PlayerPlaces;
        foreach (var (place, tribe) in Peace.Camps())
        {
            if (tribe < 0 || Peace.Book.BondOf(tribe, hours) < Bond.Friendly || !players.Any(p => Vector3.Distance(p, place) < FindsCamp))
                continue;
            if (All.Any(d => d.Tribe == tribe && hours < d.Until && States.TryGetValue(d.Id, out var state) && Vector3.Distance(state.Place, place) < OneCamp))
                continue;
            var camp = (int)place.x * 10000 + (int)place.z;
            var chosen = Peace.Friends.Where(f => f.Tribe == tribe && f.Bond >= Bond.Friendly && !f.Helps && !f.Hurt && Wild.HasBody(f.Actor, f.Id) && All.All(d => d.Id != f.Id) && Vector3.Distance(f.Position, place) < AtCamp)
                .MinBy(f => players.Min(p => Vector3.Distance(p, f.Position)));
            if (chosen != null)
            {
                EmptySince.Remove(camp);
                Add(new Dealer(chosen.Id, tribe, hours + TradeRules.VisitLasts, false, false));
                continue;
            }

            EmptySince.TryAdd(camp, now);
            if (now - EmptySince[camp] < NobodyFor)
                continue;
            EmptySince.Remove(camp);
            if (Send(tribe, place, 25f, 45f, hours, false))
                return;
        }
    }

    /// <summary>Every few days one of a friendly tribe sets out to the players, the ally more often than others.</summary>
    /// <returns>False when nobody can come now.</returns>
    public static bool Visit(float hours)
    {
        var friends = Enumerable.Range(0, Peace.Book.Count).Where(t => Peace.Book.BondOf(t, hours) >= Bond.Friendly).ToList();
        var players = Wild.PlayersOutside();
        if (friends.Count == 0 || players.Count == 0 || All.Any(d => d.Visits))
            return false;
        var tribe = Peace.Book.Ally >= 0 && Tribes.ByChance(0.6f) && friends.Contains(Peace.Book.Ally) ? Peace.Book.Ally : friends[UnityEngine.Random.Range(0, friends.Count)];
        if (!Send(tribe, players[UnityEngine.Random.Range(0, players.Count)], 70f, 110f, hours, true))
            return false;
        Visits++;
        Peace.Say($"{Peace.NameOf(tribe)} sends you a trader. He carries a big sack" + (Settings.MapMarks.Value ? ", and the bag on your map shows where he is." : "."));
        return true;
    }

    /// <summary>For tests: when he does not come by himself, he is put next to the player, so that trading can be tested all the same.</summary>
    public static string Bring(Vector3 player, float hours)
    {
        const float near = 5f;
        if (Nearest() <= near)
            return "PASS he came by himself";
        var before = Describe();
        if (All.FirstOrDefault(d => hours < d.Until) is not { } dealer)
            return "FAIL nobody trades";
        if (States.TryGetValue(dealer.Id, out var state) && state.Body is { } body && body != null)
        {
            for (var i = 0; i < 12; i++)
            {
                if (Wild.OnRing(player, 3f, 4f) is not { } place || Vector3.Distance(place, player) > near)
                    continue;
                state.Goal = null;
                body.SetPositionAndRotation(place, Quaternion.LookRotation(Vector3.ProjectOnPlane(player - place, Vector3.up)), true);
                return $"PASS PUT HERE BY COMMAND, he did not come by himself: {before}";
            }

            return "FAIL no dry ground next to the player";
        }

        // Far away he is only data: another one takes his place.
        var at = All.IndexOf(dealer);
        if (!Send(dealer.Tribe, player, 3f, 6f, hours, dealer.Visits))
            return "FAIL nobody could be put here";
        Change(at, dealer with { Until = hours });
        return $"PASS ANOTHER ONE PUT HERE BY COMMAND, the first had no body: {before}";
    }

    private static bool Send(int tribe, Vector3 to, float least, float most, float hours, bool visits)
    {
        for (var i = 0; i < 8; i++)
        {
            if (Wild.OnRing(to, least, most) is not { } place)
                continue;
            var data = Wild.Spawn(Peace.GuardKinds[UnityEngine.Random.Range(0, Peace.GuardKinds.Length)], place);
            if (data == null)
                return false;
            Peace.Joins(data.UniqueId, tribe, hours + TradeRules.VisitLasts + 24f);
            data.SetDestination(to, false);
            Add(new Dealer(data.UniqueId, tribe, hours + TradeRules.VisitLasts, true, visits));
            return true;
        }

        return false;
    }

    private static void Add(Dealer dealer)
    {
        All.Add(dealer);
        States[dealer.Id] = new State();
        Trading.Changed();
        CoreLog.Info($"trading: {dealer.Id} trades for the {Tribes.Book.NameOf(dealer.Tribe)}, {(dealer.Visits ? "visits the players" : dealer.Sent ? "comes to the camp" : "lives in the camp")}");
    }

    // ---- what others ask ----

    /// <summary>He is there, calm, and a player is with him.</summary>
    public static Dealer Ready(int id) =>
        All.FirstOrDefault(d => d.Id == id) is { } dealer && States.TryGetValue(id, out var state) && state.Open && Tribes.PlayerPlaces.Any(p => Vector3.Distance(p, state.Place) < DealWithin) ? dealer : null;

    /// <summary>For all players. Somebody who goes home is not shown.</summary>
    public static IEnumerable<DealerNews> News(float hours)
    {
        foreach (var dealer in All.Where(d => hours < d.Until))
        {
            if (States.TryGetValue(dealer.Id, out var state) && (state.Open || dealer.Visits))
                yield return new DealerNews(dealer.Id, state.Body == null ? "" : Wild.NetOf(state.Body), dealer.Tribe, Rounded(state.Place.x), Rounded(state.Place.z));
        }
    }

    /// <summary>Somebody who only turns around is no news.</summary>
    private static int Rounded(float metres) => (int)MathF.Round(metres / 5f) * 5;

    public static string Describe() => All.Count == 0 ? "nobody trades" : string.Join(", ", All.Select(d => States.TryGetValue(d.Id, out var s)
        ? FormattableString.Invariant($"{d.Id} of {d.Tribe}{(d.Visits ? " visits" : "")}{(d.Sent ? " sent" : "")}, until {d.Until:0}, {(s.Body == null ? "no body" : s.Open ? "ready" : $"busy with {s.Body.GetActiveGroup()?._name ?? "nothing"}{(Peace.FriendOf(d.Id) == null ? ", not known as a friend" : "")}")}{(s.Held ? " held" : "")}{WalkOf(s)}, {(Tribes.PlayerPlaces.Count == 0 ? -1f : Tribes.PlayerPlaces.Min(p => Vector3.Distance(p, s.Place))):0.0} m away")
        : $"{d.Id} of {d.Tribe}"));

    private static string WalkOf(State state) => state.Body is not { } body || body == null || state.Goal is not { } goal ? ""
        : FormattableString.Invariant($", {Creatures.WhyNot(body)} to {goal.x:0} {goal.y:0} {goal.z:0} from {state.Place.x:0} {state.Place.y:0} {state.Place.z:0}, does {body._activeGroup?._name ?? "nothing"}");

    /// <summary>For tests: how far the nearest one is who is ready.</summary>
    public static float Nearest() => States.Values.Where(s => s.Open).Select(s => Tribes.PlayerPlaces.Min(p => Vector3.Distance(p, s.Place))).DefaultIfEmpty(float.MaxValue).Min();
}
