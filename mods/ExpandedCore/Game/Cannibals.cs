using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using Endnight.Utilities;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using Sons.Animation.Mae;
using Sons.StatSystem;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Cannibals split between players, take turns, go around, dare more, run away when hurt and come back with help.
/// They only do what the game lets them do: when one of them begins an action, it is swapped for another action of his own that fits the plan.
/// The host decides everything. The plan is in <see cref="Tactics"/>, the names of the actions in <see cref="Moves"/>.
/// </summary>
internal sealed class Cannibals : IFeature
{
    private const float LookEvery = 1f;
    private const float PlanEvery = 0.5f;
    internal const float KnownFor = 6f;
    private const float FightOver = 20f;
    private const float Seen = 60f; // Metres to a player, further away nobody is looked at.
    private const float TooAfraid = 70f;
    private const float Panic = 90f; // He flees, no friend can stop him.
    private const float Angry = 45f; // Below about 40 the game does not let them attack.
    private const float VeryAngry = 60f;
    private const float FarEnough = 30f;
    private const float LongestRetreat = 25f;
    private const float Calls = 45f;
    private const float CallsHurt = 80f; // He runs to them himself.
    private const float Arrived = 12f;
    private const int MostFighters = 16;
    private const int MostChecks = 14;
    private const int MostLines = 60;

    public static readonly Type[] GameTypes =
    {
        typeof(PlayerStimuli), typeof(MonoBehaviourStimuli), typeof(IStimuli), typeof(VailController), typeof(StateSet), typeof(Group), typeof(GroupListItem), typeof(Thought),
        typeof(Condition), typeof(ConditionSet), typeof(MaeSequence), typeof(VailActor.ActiveStimuliInfo), typeof(Stat), typeof(PlayerLocation), typeof(Sons.Ai.Vail.Priority),
    };

    internal enum Range
    {
        VeryClose,
        Near,
        Far,
        Metres,
    }

    /// <summary>One action a cannibal can do to an enemy.</summary>
    internal sealed record Option(Group Group, Thought Thought, Move Move, string Name, Range Range, float Metres);

    /// <summary>What a kind of cannibal can do at all. Shared by everybody of the kind.</summary>
    internal sealed class Mind
    {
        public readonly Dictionary<Move, List<Option>> Options = new();
        public readonly Dictionary<IntPtr, Move> Moves = new();
    }

    internal sealed class Player
    {
        public int Id;
        public PlayerStimuli Stimuli;
        public IntPtr Pointer;
        public PlayerLocation Location;
        public Vector3 Position;
        public bool Down;
        public float KnownUntil = -1f;
        /// <summary>Where one of them saw him last, and which way he went. For <see cref="Hunters"/>.</summary>
        public Vector3 LastSeen, Heading;
        public bool Near; // Of anybody who fights.
    }

    internal sealed class Member
    {
        public VailActor Actor;
        public int Id;
        public string Name;
        public Mind Mind;
        public Stat Fear;
        public Stat Anger;
        public Role Role;
        public int Target;
        public float Since;
        public Vector3 Position;
        public float Health = 1f;
        public bool Afraid;
        public bool Rolled; // Retreats at most once.
        public float AwayAt;
        public int Goes; // For whom, as the game says.
        public bool Knows; // Where a player is: sees one, or is close to the one he goes for.
        public Move Doing;
        public bool WentAround;
        public bool Called; // And has not arrived yet.
    }

    /// <summary>For tests.</summary>
    internal sealed class Counts
    {
        public int Swapped;
        public int Took;
        public int NoFit;
        public int Flanked;
        public int Retreats;
        public int Returns;
        public int Helpers;
        public int Arrived;
        public int Reinforcements;
        public int GaveUp;
        public int Together;
        public int Samples;
        public int Split;

        public override string ToString() => $"actions swapped {Swapped} (game took {Took}, nothing fitted {NoFit} times), went around {Flanked}, retreats {Retreats}, came back {Returns}, helpers called {Helpers}, arrived {Arrived}, " +
                                             $"joined because of more players {Reinforcements}, stayed away {GaveUp}, attacking one player at the same time at most {Together}, on two or more players in {Split} of {Samples} looks";
    }

    private static readonly SafeMode Safe = new();
    internal static readonly Dictionary<IntPtr, Member> Members = new();
    private static readonly Dictionary<IntPtr, Mind> Minds = new();
    internal static readonly List<Player> Players = new();
    private static readonly Queue<string> Lines = new();
    /// <summary>What they chose by themselves or by us: attacks and hesitations, without [0] and with [1] this feature.</summary>
    private static readonly int[] Attacks = new int[2], Hesitations = new int[2];
    private static int Waited;
    private static bool _patched;
    private static bool _ours;
    private static long _hooked;
    private static float _seriousAt = -1f;
    /// <summary>How the last fight began, and why the last call brought nobody. For tests.</summary>
    private static string _beganWith = "", _whyNobody = "";
    private static bool _beganUnhurt;
    private static IntPtr _expected;

    private readonly Queue<Member> _todo = new();
    private float _nextLook;
    private float _nextPlan;
    private float _lastFighter;
    private bool _calledMore;

    public string Name => "cannibals";
    public float Rest => Members.Count > 0 || _todo.Count > 0 ? 0f : 0.1f;
    public string Doing { get; private set; } = "";
    public static Counts Count { get; private set; } = new();
    private static bool Watching { get; set; }
    private static readonly Remembered<Cunning> Levels = new(Tactics.Parse);
    internal static Cunning Level => Levels.Of(Settings.Cannibals.Value);
    private static bool Usable => _patched && !Safe.Off && Session.Ready && !BoltNetwork.isClient;

    public long TakeHooked()
    {
        var took = _hooked;
        _hooked = 0;
        return took;
    }

    public static void Patch(HarmonyLib.Harmony harmony)
    {
        try
        {
            HarmonyMethod Mine(string name) => new(typeof(Cannibals).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));
            harmony.Patch(AccessTools.Method(typeof(VailActor), nameof(VailActor.PerformAction)) ?? throw new MissingMethodException("PerformAction"), Mine(nameof(BeforeAction)), Mine(nameof(AfterAction)));
            _patched = true;
        }
        catch (Exception e)
        {
            CoreLog.Fail($"cannibals: stay as in the game: {e}");
        }
    }

    /// <summary>Reading a kind's actions takes a few ms, so it is done for all kinds right after loading.</summary>
    public bool Prepare()
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld)
            return false;
        if (BoltNetwork.isClient)
            return true;
        foreach (var type in Enum.GetValues<VailActorTypeId>())
        {
            if (VailTypes.GetActorClass(type) != VailActorClassId.Cannibal)
                continue;
            var prefab = SonsSdk.ActorTools.GetPrefab(type);
            if (prefab != null && prefab._controller != null)
                MindOf(prefab);
        }

        FindPlayers(0f);
        // Every step once, with whoever is there, so that nothing is new in a fight. Nobody is made to do anything.
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || actor.IsDead())
                continue;
            var member = Meet(actor, 0f);
            Members.Clear();
            Refresh(member, 0f, true);
            foreach (var player in Players)
            {
                foreach (var option in member.Mind.Options.Values.SelectMany(o => o).Take(3))
                    _ = Fits(member, option, player, 1f);
            }

            _ = (Busy(actor), actor.FamilyId);
            _ = CanHelp(actor.transform.position, actor, true);
            _ = ByDistance(new List<(VailActor, float)> { (actor, 2f), (actor, 1f) }); // Sorting is only compiled when there is something to sort.
            WarmFight(actor, member);
            break;
        }

        Tactics.Warm();
        CoreLog.Info($"cannibals: {Level}, {Minds.Count} kinds: {string.Join(", ", Minds.Values.Select(m => string.Join("+", m.Options.Select(o => $"{o.Value.Count} {o.Key}"))))}");
        Forget();
        return true;
    }

    /// <summary>A fight of two against two on paper: sums and searches are only compiled when there is something in them.</summary>
    private void WarmFight(VailActor actor, Member member)
    {
        var second = Meet(actor, 0f);
        (member.Goes, member.Doing, second.Goes, second.Doing) = (1, Move.Attack, 2, Move.Attack);
        second.Id++;
        Members.Clear();
        Members[actor.Pointer] = member;
        Members[IntPtr.Zero] = second;
        Player twin = null;
        if (Players.FirstOrDefault() is { } player)
            Players.Add(twin = new Player { Id = player.Id + 1, Location = player.Location, Stimuli = player.Stimuli, Pointer = player.Pointer });
        try
        {
            (_seriousAt, _calledMore) = (0f, true); // Calls nobody.
            Plan(0f);
            Look(0f);
        }
        finally
        {
            if (twin != null)
                Players.Remove(twin);
            Count = new Counts();
        }
    }

    public void Reset()
    {
        Safe.Reset();
        Forget();
        Minds.Clear();
        Players.Clear();
        Lines.Clear();
        Count = new Counts();
        Watching = false;
    }

    private void Forget()
    {
        Members.Clear();
        _todo.Clear();
        _seriousAt = -1f;
        _calledMore = false;
        _nextLook = _nextPlan = 0f;
    }

    public void Update(float now)
    {
        if (!Usable || (Level == Cunning.Off && !Watching) || !LocalPlayer.IsInWorld || Time.timeScale == 0f)
        {
            if (Members.Count > 0)
                Forget();
            return;
        }

        if (_todo.Count > 0)
        {
            Doing = "one of them";
            var member = _todo.Dequeue();
            if (!Gone(member))
                Refresh(member, now, false);
        }
        else if (now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            Doing = "who fights";
            Look(now);
        }
        else if (Members.Count > 0 && now >= _nextPlan)
        {
            _nextPlan = now + PlanEvery;
            Doing = "plan";
            Plan(now);
            foreach (var member in Members.Values)
                _todo.Enqueue(member);
        }
    }

    // ---- who fights ----

    private void Look(float now)
    {
        FindPlayers(now);
        foreach (var gone in Members.Where(m => Gone(m.Value)).Select(m => m.Key).ToList())
            Members.Remove(gone);
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (Members.Count >= MostFighters)
                break;
            if (actor == null || Members.ContainsKey(actor.Pointer) || actor.ClassId != VailActorClassId.Cannibal || !actor.IsInCombatAwareState() || actor.IsDead() || Tribes.RunsHome(actor) || Peace.IsCalm(actor))
                continue;
            var place = actor.transform.position;
            if (Players.Any(p => Vector3.Distance(p.Position, place) < Seen))
                Meet(actor, now);
        }

        // Whoever calmed down is left to the game.
        foreach (var calm in Members.Where(m => m.Value.Role is not (Role.Retreat or Role.Return) && !m.Value.Actor.IsInCombatAwareState()).Select(m => m.Key).ToList())
            Members.Remove(calm);
        if (Members.Count > 0)
        {
            _lastFighter = now;
        }
        else if (_seriousAt >= 0f && now - _lastFighter > FightOver)
        {
            _seriousAt = -1f;
            _calledMore = false;
            Note("the fight is over");
        }
    }

    private static bool Gone(Member member) => member.Actor == null || !member.Actor.isActiveAndEnabled || member.Actor.IsDead();

    private static Member Meet(VailActor actor, float now)
    {
        var member = new Member { Actor = actor, Id = actor.UniqueId, Name = $"{actor.TypeId} {actor.UniqueId}", Mind = MindOf(actor), Since = now, Position = actor.transform.position };
        var stats = actor.GetStatsManager()?.GetStatsManager()?.Stats;
        if (stats != null)
        {
            foreach (var stat in stats)
            {
                if (stat == null)
                    continue;
                var name = stat._statName;
                if (string.IsNullOrEmpty(name))
                    name = stat.GetName();
                if (name == "FearStat")
                    member.Fear = stat;
                else if (name == "AngerStat")
                    member.Anger = stat;
            }
        }

        Members[actor.Pointer] = member;
        return member;
    }

    private static void FindPlayers(float now)
    {
        foreach (var gone in Players.Where(p => p.Location == null || p.Stimuli == null).ToList())
            Players.Remove(gone);
        foreach (var location in PlayerLocation._players)
        {
            if (location == null || Players.Any(p => p.Location.Pointer == location.Pointer))
                continue;
            var stimuli = location.GetComponentInChildren<PlayerStimuli>(true);
            if (stimuli == null)
                stimuli = location.transform.root.GetComponentInChildren<PlayerStimuli>(true);
            if (stimuli != null)
                Players.Add(new Player { Id = location.GetInstanceID(), Location = location, Stimuli = stimuli, Pointer = stimuli.Pointer });
        }

        foreach (var player in Players)
        {
            player.Position = player.Location.transform.position;
            player.Down = Virginia.IsDying(player.Location.gameObject);
        }
    }

    private static Mind MindOf(VailActor actor)
    {
        var controller = actor._controller;
        if (controller == null)
            return new Mind();
        if (Minds.TryGetValue(controller.Pointer, out var mind))
            return mind;
        Minds[controller.Pointer] = mind = new Mind();
        foreach (var state in new[] { State.Combat, State.World, State.LeaveCombat, State.Stalking })
        {
            var name = state._name;
            if (!controller.HasStateSet(state))
                continue;
            foreach (var item in controller.GetStateSet(state)._groupsList)
            {
                var group = item?._group;
                if (group == null || group._thoughts == null)
                    continue;
                foreach (var thought in group._thoughts)
                {
                    if (thought == null)
                        continue;
                    var sequence = thought.GetSequence();
                    var what = sequence == null ? "" : sequence.name;
                    // No animation, only another state: notices somebody or loses him.
                    var move = what == "" ? thought._state?._name is "Combat" or "World" or "LeaveCombat" ? Move.Notice : Move.Other : Moves.Of(what);
                    var target = thought._stimuliTargetId ?? "";
                    // "Attack" also is what they do to animals and to whoever hurt them.
                    var enemy = target is "Groups/Enemy" or "Player" || move == Move.Charge;
                    if (!enemy && move != Move.Notice)
                        move = Move.Other;
                    mind.Moves[thought.Pointer] = move;
                    if (name != "Combat" || move is Move.Other or Move.Notice || group._sequenceOnly)
                        continue;
                    var query = thought._stimuliQueryType ?? "";
                    Range? range = query.EndsWith("VeryClose") ? Range.VeryClose : query.EndsWith("Near") ? Range.Near : query.EndsWith("Far") ? Range.Far : query.EndsWith("Distance") ? Range.Metres : null;
                    if (range == null)
                        continue;
                    if (!mind.Options.TryGetValue(move, out var options))
                        mind.Options[move] = options = new List<Option>();
                    options.Add(new Option(group, thought, move, $"{group._name}: {what}", range.Value, thought._maxDistance));
                }
            }
        }

        return mind;
    }

    // ---- one of them ----

    /// <summary>Sees the player, or is so close that he need not.</summary>
    internal static bool Notices(VailActor actor, Player player, float anyway) =>
        Vector3.Distance(player.Position, actor.transform.position) is var away && (away < anyway || (away < Tactics.Reach && player.Stimuli != null && actor.CanSeeCached(player.Stimuli)));

    private void Refresh(Member member, float now, bool dry)
    {
        var actor = member.Actor;
        member.Position = actor.transform.position;
        var most = actor.GetMaxHealth();
        member.Health = most > 0f ? actor.GetHealth() / most : 1f;
        var fear = member.Fear?._currentValue ?? 0f;
        member.Afraid = fear > TooAfraid && member.Role is not (Role.Retreat or Role.Return);
        var thinks = actor._activeThought;
        member.Doing = thinks == null ? Move.Other : member.Mind.Moves.GetValueOrDefault(thinks.Pointer, Move.Other);
        var goal = actor._activeStimuli?.MonoStimuli;
        (member.Goes, member.Knows) = (0, false);
        foreach (var player in Players)
        {
            if (goal != null && goal.Pointer == player.Pointer)
                member.Goes = player.Id;
            // The game lets them run after a player they cannot know about any more.
            if (!Notices(actor, player, member.Goes == player.Id ? HunterRules.Feels : 0f))
                continue;
            member.Knows = true;
            player.KnownUntil = now + KnownFor;
            if (dry || Vector3.Distance(player.Position, player.LastSeen) is not (var moved and > 0.7f))
                continue;
            player.Heading = moved < 20f ? player.Position - player.LastSeen : Vector3.zero;
            player.LastSeen = player.Position;
        }

        if (dry || Level == Cunning.Off)
            return;
        if (member.Health < 0.98f && _seriousAt < 0f)
            Serious(now, $"{member.Name} was hurt", true);
        if (_seriousAt < 0f && member.Goes != 0 && Tactics.Begins(member.Doing, member.Anger?._currentValue ?? 0f))
            Serious(now, $"{member.Name} goes for a player ({member.Doing})");
        if (_seriousAt < 0f)
            return;
        if (member.Role is Role.Attack or Role.Return && member.Anger is { } anger && anger._currentValue < Angry)
            anger._currentValue = Angry;
        if (member.Role == Role.Flank && !member.WentAround && Find(member.Target) is { } around && Vector3.Distance(around.Position, member.Position) < 14f && Tactics.Ahead(AsFighter(member, now), AsFoe(around, now)) < 0.2f)
        {
            member.WentAround = true;
            Count.Flanked++;
            Note($"{member.Name} is at the side or behind his player");
        }

        if (member.Called && Find(member.Target) is { } wanted && Vector3.Distance(wanted.Position, member.Position) < Arrived)
        {
            member.Called = false;
            Count.Arrived++;
            Note($"{member.Name} has come to help");
        }

        if (member.Role == Role.Retreat)
            KeepAway(member, now);
        else if (member.Role == Role.Return && member.Doing is not (Move.Charge or Move.Attack or Move.Closer) && now - member.AwayAt > 2f && !Busy(member.Actor))
            KeepComing(member, now);
        else if (!member.Rolled && member.Health < Tactics.RetreatBelow(Level) && member.Health > 0f)
            MayRetreat(member, now);
    }

    private static void MayRetreat(Member member, float now)
    {
        if (Members.Values.Count(m => m.Role == Role.Retreat) >= Tactics.RetreatingAtOnce(Math.Max(1, Players.Count(p => p.Near))) || Busy(member.Actor))
            return;
        member.Rolled = true;
        if (UnityEngine.Random.value > (AlwaysRetreat ? 1f : Tactics.RetreatChance(Level)))
        {
            Note($"{member.Name} is hurt and fights on");
            return;
        }

        SetRole(member, Role.Retreat, now);
        Count.Retreats++;
        Note(FormattableString.Invariant($"{member.Name} retreats with {member.Health * 100f:0} % health"));
        Away(member, now);
    }

    /// <summary>For tests: no chance in it.</summary>
    private static bool AlwaysRetreat { get; set; }

    /// <summary>Being hit, falling or lying is never interrupted.</summary>
    internal static bool Busy(VailActor actor) => LegShots.IsFalling(actor) || actor.IsProne() || actor.IsDying() || actor.GetActiveGroup() is { } group && group != null && IsUrgent(group);

    private static bool IsUrgent(Group group) => group._priorityValue?._id is "VeryHigh" or "Critical";

    private static Player Nearest(Vector3 place) => Players.Where(p => !p.Down).OrderBy(p => Vector3.Distance(p.Position, place)).FirstOrDefault() ?? Players.FirstOrDefault();

    private static void Away(Member member, float now)
    {
        member.AwayAt = now;
        if (Nearest(member.Position) is not { } player || !member.Mind.Options.TryGetValue(Move.Flee, out var ways))
            return;
        // Without the game's conditions: he does not need to be scared to be clever.
        var way = Furthest(ways);
        Perform(member, way, player);
    }

    /// <summary>He is hurt and gets away to come back with others, or was just called.</summary>
    internal static bool FetchesHelp(VailActor actor) => Members.TryGetValue(actor.Pointer, out var member) && member.Role is Role.Retreat or Role.Return;

    /// <summary>He has something better to do than to fight, see <see cref="Tribes"/>.</summary>
    internal static void LetGo(VailActor actor) => Members.Remove(actor.Pointer);

    /// <summary>Works whether this feature is on or not.</summary>
    /// <returns>False when he is falling or hit right now, or cannot do it.</returns>
    internal static bool RunAway(VailActor actor, MonoBehaviourStimuli from)
    {
        if (from == null || Busy(actor) || !MindOf(actor).Options.TryGetValue(Move.Flee, out var ways))
            return false;
        return Do(actor, Furthest(ways), from);
    }

    /// <summary>What an action of his means.</summary>
    internal static Move MoveOf(VailActor actor, Thought thought) => thought == null ? Move.Other : MindOf(actor).Moves.GetValueOrDefault(thought.Pointer, Move.Other);

    /// <summary>He goes for somebody who is no player, such as a bear. Works whether this feature is on or not.</summary>
    internal static bool GoFor(VailActor actor, MonoBehaviourStimuli target, float distance)
    {
        if (target == null || Busy(actor))
            return false;
        var options = MindOf(actor).Options;
        if (!options.TryGetValue(distance > 4f ? Move.Charge : Move.Attack, out var ways) && !options.TryGetValue(Move.Attack, out ways))
            return false;
        if (actor.GetState()?._name != "Combat")
            actor.SetCurrentState(State.Combat, false);
        return Do(actor, ways[UnityEngine.Random.Range(0, ways.Count)], target);
    }

    /// <summary>One way to flee is a real run, the other only backs off some metres.</summary>
    private static Option Furthest(List<Option> ways) => ways.FirstOrDefault(w => w.Name.EndsWith("FleeFromStimuli")) ?? ways[0];

    private static bool Perform(Member member, Option option, Player player)
    {
        Tribes.Moved(member.Actor);
        var took = Do(member.Actor, option, player.Stimuli);
        Count.Swapped++;
        Count.Took += took ? 1 : 0;
        Note($"{member.Name} is told \"{option.Name}\", {(took ? "does it" : "does NOT do it")}");
        return took;
    }

    private static bool Do(VailActor actor, Option option, MonoBehaviourStimuli target)
    {
        _ours = true;
        try
        {
            Orders.Told(actor, "cannibals", option.Name);
            actor.PerformAction(option.Group, target.Cast<IStimuli>(), option.Thought, false);
        }
        finally
        {
            _ours = false;
        }

        var thought = actor._activeThought;
        return thought != null && thought.Pointer == option.Thought.Pointer;
    }

    private static void KeepAway(Member member, float now)
    {
        var distance = Players.Count == 0 ? FarEnough : Players.Min(p => Vector3.Distance(p.Position, member.Position));
        var time = now - member.Since;
        if (distance >= FarEnough || (time > 14f && distance > FarEnough * 0.6f))
            ComeBack(member, now);
        else if (time > LongestRetreat)
            GiveUp(member, now, "he does not get away");
        else if (member.Doing != Move.Flee && now - member.AwayAt > 1f && !Busy(member.Actor))
            Away(member, now);
    }

    /// <summary>From far away he sees nobody and would stop after a few steps.</summary>
    private static void KeepComing(Member member, float now)
    {
        if (Find(member.Target) is not { Down: false } target || !Tactics.IsOnTheWay(AsFighter(member, now), new[] { AsFoe(target, now) }) || !member.Mind.Options.TryGetValue(Move.Charge, out var ways))
            return;
        member.AwayAt = now;
        target.KnownUntil = Math.Max(target.KnownUntil, now + KnownFor);
        if (member.Actor.GetState()?._name != "Combat")
            member.Actor.SetCurrentState(State.Combat, false);
        // Without the game's conditions, they are for somebody who sees his enemy.
        Perform(member, ways.FirstOrDefault(w => w.Name.EndsWith("RunToHelpFight")) ?? ways[0], target);
    }

    private static void GiveUp(Member member, float now, string why)
    {
        Count.GaveUp++;
        SetRole(member, Role.Free, now);
        Note($"{member.Name} stays away: {why}");
    }

    private static void ComeBack(Member member, float now)
    {
        var target = Find(member.Target) ?? Nearest(member.Position);
        if (target == null)
        {
            GiveUp(member, now, "no player is there");
            return;
        }

        var helpers = Call(member.Position, member.Actor, Tactics.Helpers(Level, Players.Count(p => !p.Down)), target, now, true);
        Count.Helpers += helpers;
        if (helpers == 0 && !Members.Values.Any(m => m != member && m.Role is Role.Attack or Role.Flank or Role.Distract))
        {
            GiveUp(member, now, "nobody is left to help him");
            return;
        }

        Count.Returns++;
        Note($"{member.Name} comes back, {helpers} called to help{(helpers == 0 ? $" ({_whyNobody})" : "")}");
        Send(member, target, now);
    }

    /// <summary>The nearest of them who know nothing of the fight yet, then those who are in it but have lost heart.</summary>
    private static List<VailActor> CanHelp(Vector3 place, VailActor caller, bool rally)
    {
        int tooFar = 0, fighting = 0, unable = 0;
        var found = new List<(VailActor Actor, float Distance)>();
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || actor.Pointer == caller.Pointer || actor.ClassId != VailActorClassId.Cannibal || actor.IsDead() || (int)actor.AreaMask != (int)caller.AreaMask || Tribes.RunsHome(actor) || Peace.IsCalm(actor))
                continue;
            var known = Members.GetValueOrDefault(actor.Pointer);
            if (known == null ? actor.GetState()?._name is not ("World" or "LeaveCombat" or "Stalking") : !rally || known.Role != Role.Free || known.Fear is { _currentValue: >= Panic } || known.Health < Tactics.RetreatBelow(Level) || Busy(actor))
            {
                if (known is { Role: not Role.Free })
                    fighting++;
                else
                    unable++;
                continue;
            }

            var distance = Vector3.Distance(actor.transform.position, place);
            if (distance < (rally ? CallsHurt : Calls))
                found.Add((actor, distance + (actor.FamilyId == caller.FamilyId ? 0f : 20f) + (known == null ? 0f : 100f)));
            else
                tooFar++;
        }

        _whyNobody = $"{fighting} others fight already, {unable} hurt, in panic, on the ground or busy, {tooFar} too far away";

        return ByDistance(found);
    }

    private static List<VailActor> ByDistance(List<(VailActor Actor, float Distance)> found) => found.OrderBy(c => c.Distance).Select(c => c.Actor).ToList();

    /// <param name="rally">Also those who are in the fight already but do nothing.</param>
    private static int Call(Vector3 place, VailActor caller, int most, Player target, float now, bool rally = false)
    {
        if (most <= 0)
            return 0;
        var called = new List<VailActor>();
        foreach (var actor in CanHelp(place, caller, rally))
        {
            var known = Members.GetValueOrDefault(actor.Pointer);
            if (called.Count >= most || (known == null && Members.Count >= MostFighters))
                break;
            var helper = known ?? Meet(actor, now);
            helper.Called = Vector3.Distance(helper.Position, target.Position) > Arrived * 1.5f; // The others are there already.
            Send(helper, target, now);
            called.Add(actor);
        }

        return called.Count;
    }

    private static void Send(Member member, Player target, float now)
    {
        target.KnownUntil = now + KnownFor * 2f;
        member.Target = target.Id;
        member.Afraid = false;
        SetRole(member, Role.Return, now);
        if (member.Fear is { } fear && fear._currentValue > 25f)
            fear._currentValue = 25f;
        if (member.Anger is { } anger && anger._currentValue < VeryAngry)
            anger._currentValue = VeryAngry;
        if (member.Actor.GetState()?._name != "Combat")
            member.Actor.SetCurrentState(State.Combat, false);
        if (Pick(member, target, new[] { Move.Charge, Move.Attack, Move.Closer }) is { } way && !Busy(member.Actor))
            Perform(member, way, target);
    }

    private static void SetRole(Member member, Role role, float now)
    {
        if (member.Role == role)
            return;
        member.Role = role;
        member.Since = now;
        member.WentAround = false;
    }

    // ---- the plan ----

    private static void Serious(float now, string why, bool hurt = false)
    {
        _beganWith = why;
        _beganUnhurt = !hurt && Members.Values.All(m => m.Health > 0.98f);
        _seriousAt = now;
        Note($"the fight is on: {why}");
    }

    private void Plan(float now)
    {
        foreach (var player in Players)
        {
            player.Position = player.Location == null ? player.Position : player.Location.transform.position;
            player.Near = Members.Values.Any(m => (m.Role == Role.Return && m.Target == player.Id) || Vector3.Distance(m.Position, player.Position) < Tactics.Reach);
        }

        Sample();
        if (_seriousAt < 0f || Level == Cunning.Off)
            return;
        var fighters = Members.Values.Select(m => AsFighter(m, now)).ToList();
        var foes = Players.Where(p => p.Near).Select(p => AsFoe(p, now)).ToList();
        var orders = Tactics.Plan(fighters, foes, Level);
        foreach (var member in Members.Values)
        {
            var order = orders[member.Id];
            if (member.Role == Role.Retreat)
                continue;
            if (member.Role != order.Role || member.Target != order.Target)
                Note($"{member.Name}: {order.Role}{(member.Target != order.Target ? ", another player" : "")}");
            if (member.Target != order.Target && order.Target != 0)
                member.WentAround = false;
            member.Target = order.Target;
            SetRole(member, order.Role, now);
        }

        if (_calledMore || foes.Count(f => !f.Down) < 2)
            return;
        _calledMore = true;
        var first = Members.Values.First();
        var target = Find(first.Target) ?? Players.First(p => p.Near);
        var more = Call(first.Position, first.Actor, Tactics.Reinforcements(Level, foes.Count(f => !f.Down)), target, now);
        Count.Reinforcements += more;
        Note($"{more} more join against {foes.Count} players");
    }

    /// <summary>What really happens, whatever was planned.</summary>
    private static void Sample()
    {
        var active = Members.Values.Where(m => m.Goes != 0).ToList();
        if (active.Count == 0)
            return;
        Count.Together = Math.Max(Count.Together, active.Where(m => m.Doing == Move.Attack).GroupBy(m => m.Goes).Select(g => g.Count()).DefaultIfEmpty(0).Max());
        if (active.Count < 2 || Players.Count(p => p.Near) < 2)
            return;
        Count.Samples++;
        if (active.Select(m => m.Goes).Distinct().Count() > 1)
            Count.Split++;
    }

    private static Fighter AsFighter(Member m, float now) => new(m.Id, m.Position.x, m.Position.z, m.Target, m.Role, now - m.Since, m.Afraid);

    private static Foe AsFoe(Player p, float now)
    {
        var face = p.Location.transform.forward;
        return new Foe(p.Id, p.Position.x, p.Position.z, p.Down, p.KnownUntil >= now, face.x, face.z);
    }

    private static Player Find(int id)
    {
        foreach (var player in Players)
        {
            if (player.Id == id && player.Stimuli != null)
                return player;
        }

        return null;
    }

    // ---- choosing one of his actions ----

    private static Option Pick(Member member, Player player, IReadOnlyList<Move> moves)
    {
        var distance = Vector3.Distance(member.Actor.transform.position, player.Position);
        var checks = 0;
        foreach (var move in moves)
        {
            if (!member.Mind.Options.TryGetValue(move, out var options))
                continue;
            var first = UnityEngine.Random.Range(0, options.Count);
            for (var i = 0; i < options.Count && checks < MostChecks; i++, checks++)
            {
                var option = options[(first + i) % options.Count];
                if (Fits(member, option, player, distance))
                    return option;
            }
        }

        return null;
    }

    /// <summary>The game's own rules for this action, but asked for the player of the plan.</summary>
    private static bool Fits(Member member, Option option, Player player, float distance)
    {
        var actor = member.Actor;
        var most = option.Range switch
        {
            Range.VeryClose => actor.GetVeryCloseDistance(),
            Range.Near => actor.GetNearDistance(),
            Range.Far => actor.GetFarDistance(),
            _ => option.Metres,
        };
        if (distance > most || actor.GroupInCooldown(option.Group))
            return false;
        var stimuli = player.Stimuli.Cast<IStimuli>();
        var set = option.Group._conditionSet;
        return (set == null || set.MatchesConditions(actor, stimuli)) && option.Thought.ActorPassesConditions(actor, stimuli, false);
    }

    /// <summary>Called when a character begins something new, about once in a second or two for each.</summary>
    private static void BeforeAction(VailActor __instance, ref Group group, ref IStimuli stimuli, ref Thought thought, bool isFollowingSequence)
    {
        if (_ours || Members.Count == 0 || !Members.TryGetValue(__instance.Pointer, out var member))
            return;
        var start = Stopwatch.GetTimestamp();
        try
        {
            Change(member, ref group, ref stimuli, ref thought, isFollowingSequence);
        }
        catch (Exception e)
        {
            CoreLog.Fail($"cannibals: {e}");
            if (Safe.Error(Time.realtimeSinceStartup))
                CoreLog.Fail("cannibals: too many errors, as in the game until the main menu");
        }

        _hooked += Stopwatch.GetTimestamp() - start;
    }

    private static void Change(Member member, ref Group group, ref IStimuli stimuli, ref Thought thought, bool following)
    {
        if (!Usable || group == null || thought == null || LegShots.IsFalling(member.Actor))
            return;
        var move = member.Mind.Moves.GetValueOrDefault(thought.Pointer, Move.Other);
        var goes = 0;
        if (stimuli != null)
        {
            foreach (var player in Players)
            {
                if (player.Pointer == stimuli.Pointer)
                    goes = player.Id;
            }
        }

        if (Level == Cunning.Off)
        {
            Choice(move, goes, 0);
            return;
        }

        var now = Time.realtimeSinceStartup;
        if (_seriousAt < 0f && goes != 0 && Tactics.Begins(move, member.Anger?._currentValue ?? 0f))
            Serious(now, $"{member.Name} goes for a player ({move})");
        if (_seriousAt < 0f || member.Role == Role.Free || (following && member.Role != Role.Retreat))
        {
            Choice(move, goes, 1, member.Role);
            return;
        }

        if (member.Role == Role.Retreat)
        {
            // Being hit and falling go on as in the game.
            if (move == Move.Other && IsUrgent(group) || Nearest(member.Position) is not { } from || !member.Mind.Options.TryGetValue(Move.Flee, out var ways))
                return;
            if (move == Move.Flee)
                return;
            var way = Furthest(ways);
            Swap(member, way, from, ref group, ref stimuli, ref thought);
            return;
        }

        // Kelvin and Virginia may be attacked as always.
        if (Find(member.Target) is not { } target || (goes == 0 && move is Move.Attack or Move.Taunt or Move.Flank))
            return;
        var distance = Vector3.Distance(member.Actor.transform.position, target.Position);
        var right = goes == target.Id;
        var wanted = Tactics.Wanted(member.Role, move, distance, right, UnityEngine.Random.value < Tactics.Commits(Level));
        if (wanted.Count > 0)
        {
            if (Pick(member, target, wanted) is { } option)
            {
                Swap(member, option, target, ref group, ref stimuli, ref thought);
                Choice(option.Move, target.Id, 1, member.Role);
                return;
            }

            Count.NoFit++;
            // The same action, but at the right player.
            if (!right && goes != 0 && thought.ActorPassesConditions(member.Actor, target.Stimuli.Cast<IStimuli>(), false))
                stimuli = target.Stimuli.Cast<IStimuli>();
        }

        Choice(move, goes, 1, member.Role);
    }

    private static void Swap(Member member, Option option, Player player, ref Group group, ref IStimuli stimuli, ref Thought thought)
    {
        if (Watching)
            Note(FormattableString.Invariant($"{member.Name} ({member.Role}, {Vector3.Distance(member.Position, player.Position):0} m) does \"{option.Name}\" instead of \"{group._name}\""));
        Tribes.Moved(member.Actor);
        Orders.Told(member.Actor, "cannibals", option.Name);
        group = option.Group;
        thought = option.Thought;
        stimuli = player.Stimuli.Cast<IStimuli>();
        _expected = option.Thought.Pointer;
        Count.Swapped++;
    }

    private static void AfterAction(VailActor __instance)
    {
        if (_expected == IntPtr.Zero)
            return;
        var active = __instance._activeThought;
        if (active != null && active.Pointer == _expected)
            Count.Took++;
        _expected = IntPtr.Zero;
    }

    private static void Choice(Move move, int goes, int with, Role role = Role.Free)
    {
        if (goes == 0)
            return;
        // Whoever has to wait for his turn says nothing about courage.
        if (role is Role.Flank or Role.Distract)
        {
            Waited++;
            return;
        }

        if (move is Move.Attack or Move.Charge)
            Attacks[with]++;
        else if (Moves.Hesitates(move))
            Hesitations[with]++;
    }

    // ---- tests ----

    private static void Note(string text)
    {
        if (!Watching)
            return;
        CoreLog.Info($"cannibals: {text}");
        Lines.Enqueue(text);
        if (Lines.Count > MostLines)
            Lines.Dequeue();
    }

    private static string Share(int with) => Attacks[with] + Hesitations[with] == 0 ? "nothing seen" : FormattableString.Invariant($"{100f * Attacks[with] / (Attacks[with] + Hesitations[with]):0} % attacks of {Attacks[with] + Hesitations[with]} choices");

    public static string Test(string text)
    {
        if (BoltNetwork.isClient)
            return "FAIL only the host knows";
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var number = words.Length > 1 && int.TryParse(words[1], out var n) ? n : 1;
        string Check(bool good, string what) => $"{(good ? "PASS" : "FAIL")} {what}";
        switch (words.FirstOrDefault())
        {
            case "level" when words.Length == 2 && Enum.TryParse<Cunning>(words[1], true, out var level) && Enum.IsDefined(level):
                Settings.Cannibals.Value = level.ToString();
                return $"PASS cannibals fight like: {level}";
            case "watch":
                Watching = true;
                AlwaysRetreat = false;
                Lines.Clear();
                Count = new Counts();
                return Check(Usable, $"{Level}, patched {_patched}, too many errors {Safe.Off}, connection {Session.Ready}, players found {Players.Count}, kinds {Minds.Count}");
            case "unwatch":
                Watching = AlwaysRetreat = false;
                return "PASS no longer watched";
            case "count":
                Count = new Counts();
                return "PASS counted from now on";
            case "forgetchoices":
                Attacks[0] = Attacks[1] = Hesitations[0] = Hesitations[1] = Waited = 0;
                return "PASS";
            case "always":
                AlwaysRetreat = true;
                return "PASS everybody who is hurt enough retreats";
            case "last":
                return $"INFO {string.Join(" | ", Lines.TakeLast(6))}";
            case "status":
                return $"INFO {Level}, {(_seriousAt < 0f ? "no fight" : "fight")}, {Players.Count(p => p.Near)} of {Players.Count} players near: " +
                       string.Join(", ", Members.Values.Select(m => FormattableString.Invariant($"{m.Name} {m.Role} {m.Doing} health {m.Health * 100f:0} fear {m.Fear?._currentValue ?? -1f:0} anger {m.Anger?._currentValue ?? -1f:0} player {Players.FindIndex(p => p.Id == m.Goes) + 1} of plan {Players.FindIndex(p => p.Id == m.Target) + 1}"))) + $"; {Count}";
            case "players":
                return Check(Players.Count >= number, $"{Players.Count} players found");
            case "fighting":
                return Check(Members.Count >= number, $"{Members.Count} cannibals in the fight");
            case "steers":
                return Check(Count.Swapped >= 3 && Count.Took * 10 >= Count.Swapped * 8, $"{Count}");
            case "limit":
                // One more: whoever stands right at the player may always defend himself.
                var most = Tactics.AttackersPerPlayer(Level, Math.Max(1, Players.Count));
                return Check(Count.Together > 0 && Count.Together <= most + 1, $"{Count.Together} attacked one player at the same time, {most} get a turn at once; {Count}");
            case "around":
                return Check(Count.Flanked >= number, $"{Count}");
            case "split":
                return Check(Count.Samples >= 5 && Count.Split * 10 >= Count.Samples * 5, $"on two or more players in {Count.Split} of {Count.Samples} looks");
            case "retreats":
                return Check(Count.Retreats >= number, $"{Count}");
            case "returns":
                return Check(Count.Returns >= number, $"{Count}");
            case "helped":
                return Check(Count.Helpers >= number, $"{Count}{(Count.Helpers == 0 ? $"; last time {_whyNobody}" : "")}");
            case "arrived":
                return Check(Count.Arrived >= number, $"{Count}");
            case "began":
                // Before anybody was hurt: the start does not wait for the player's first hit.
                return Check(_seriousAt >= 0f && _beganUnhurt, _seriousAt < 0f ? "no fight" : $"the fight began because {_beganWith}{(_beganUnhurt ? ", nobody was hurt" : ", somebody was hurt already")}");
            case "joined":
                return Check(Count.Reinforcements >= number, $"{Count}");
            case "bolder":
                float Part(int with) => Attacks[with] / (float)Math.Max(1, Attacks[with] + Hesitations[with]);
                return Check(Attacks[0] + Hesitations[0] >= 8 && Attacks[1] + Hesitations[1] >= 8 && Part(1) > Part(0), $"as in the game {Share(0)}, with tactics {Share(1)}, not counted {Waited} choices of those who wait for their turn");
            case "untouched":
                return Check(Count.Swapped == 0, $"{Count}");
            default:
                return "FAIL core cannibals level off|normal|smart|brutal, watch, count, always, last, status, players 2, fighting 2, steers, limit, around, split, retreats, returns, helped, arrived, joined, began, bolder, untouched";
        }
    }
}
