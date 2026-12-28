using System.Diagnostics;
using System.Reflection;
using Endnight.Utilities;
using HarmonyLib;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using Sons.Gameplay;
using Sons.StatSystem;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Kelvin goes down instead of dying, helps players up (<see cref="KelvinRevive"/>), gets braver and better at his work,
/// remembers who treats him well, works through a list and looks after the base (<see cref="KelvinJobs"/>).
/// The host decides everything. The rules are in <see cref="KelvinRules"/>.
/// </summary>
internal sealed class Kelvin : IFeature
{
    private const string DataName = "kelvin", FallsName = "kelvin-falls", SharedName = "kelvin";
    private const string HelpingText = "Helping Kelvin up...";
    private const float ThinkEvery = 0.25f;
    private const float PeopleEvery = 0.5f;
    private const float EnemiesEvery = 1f;
    private const float SaveEvery = 5f;
    private const float Sees = 45f;
    private const float FightNear = 15f;
    private const float FightOver = 20f;
    private const float RunsFor = 8f;
    private const float FriendsNear = 15f;
    private const int MostLines = 60;

    public static readonly Type[] GameTypes =
    {
        typeof(Robby), typeof(RobbyOrderData), typeof(PlayerLocation), typeof(PlayerStimuli), typeof(MonoBehaviourStimuli), typeof(RobbyClearTreeStimuli), typeof(RestNowStimuli), typeof(ImmediateStimuli), typeof(Stat),
    };

    /// <summary>A player in his part of the world.</summary>
    internal sealed class Person
    {
        public string Key;
        public PlayerLocation Location;
        public Vector3 Position;
        public bool Dying;

        /// <summary>What the game takes as "from this player" in orders.</summary>
        public Transform Body
        {
            get
            {
                if (Location.IsLocalPlayer)
                    return LocalPlayer.Transform;
                var entity = Location.GetComponentInParent<BoltEntity>();
                return entity != null ? entity.transform : Location.transform.root;
            }
        }
    }

    private static readonly SafeMode Safe = new();
    private static readonly Queue<string> Lines = new();
    private static readonly Dictionary<IntPtr, string> Keys = new();
    private static bool _patched;
    private static long _hooked;
    private static float _hurtAt, _hitByPlayerAt, _runsUntil;
    private static bool _wasDown;

    private float _nextThought, _nextPeople, _nextEnemies, _nextFeel, _nextSave;
    private float _fightSeen = -1f;
    private WorldData _readFrom;
    private string _shown;
    private Stat _fear, _anger;

    public string Name => "kelvin";
    public string Doing { get; private set; } = "";
    public static VailActor Body { get; private set; }
    /// <summary>His orders, part of his body.</summary>
    public static Robby Orders { get; private set; }
    public static KelvinBook Book { get; private set; } = new();
    public static List<Person> People { get; } = new();
    public static List<(VailActor Actor, Vector3 Place)> Enemies { get; private set; } = new();
    public static bool Watching { get; private set; }
    public static bool On => _patched && !Safe.Off && Settings.Kelvin.Value && Session.Ready && !BoltNetwork.isClient;
    /// <summary>Since the last look.</summary>
    public static bool WasHurt(float since) => _hurtAt > since;

    public static CompanionFall Falls { get; } = new(new CompanionFall.Companion
    {
        Name = "Kelvin", Him = "him", Himself = "himself", CanDie = () => Settings.KelvinCanDie.Value, Tell = Tell, Note = Note,
        Save = text => Worlds.Data.Parts[FallsName] = text,
        HelperNear = (place, reach) => People.Any(p => !p.Dying && Vector3.Distance(p.Position, place) < reach),
    });

    public long TakeHooked()
    {
        var took = _hooked;
        _hooked = 0;
        return took;
    }

    public static void Patch(HarmonyLib.Harmony harmony)
    {
        HarmonyMethod Mine(string name) => name == null ? null : new HarmonyMethod(typeof(Kelvin).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));
        void Change(Type type, string method, string before, string after = null) =>
            harmony.Patch(AccessTools.Method(type, method) ?? throw new MissingMethodException(type.Name, method), Mine(before), Mine(after));
        try
        {
            Change(typeof(VailActor), nameof(VailActor.DamageActor), nameof(BeforeDamage));
            Change(typeof(VailActor), nameof(VailActor.OnDeath), nameof(BeforeDeath));
            Change(typeof(VailActor), nameof(VailActor.Revive), null, nameof(AfterRevive));
            Change(typeof(VailActor), nameof(VailActor.ServerProcessImpact), nameof(BeforeHit));
            Change(typeof(Robby), nameof(Robby.ServerGiveOrders), nameof(BeforeOrder));
            Change(typeof(Robby), nameof(Robby.OnOrderCompleted), nameof(BeforeCompleted));
            Change(typeof(Robby), nameof(Robby.ServerHelpUp), null, nameof(AfterHelpUp));
            Change(typeof(Robby), nameof(Robby.CanChopTree), null, nameof(AfterCanChop));
            Change(typeof(RobbyClearTreeStimuli), nameof(RobbyClearTreeStimuli.OnInteractAnimEvent), nameof(BeforeBlow));
            _patched = true;
        }
        catch (Exception e)
        {
            CoreLog.Fail($"kelvin: stays as in the game: {e}");
        }
    }

    public static void Init() => KelvinJobs.Init();

    public bool Prepare()
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld || !MapArt.Ready())
            return false;
        Doing = "builds the window";
        KelvinScreen.Build();
        if (BoltNetwork.isClient)
            return true;
        FindPeople();
        Falls.Warm();
        Homestead.Warm(LocalPlayer.Transform.position);
        _ = Wild.Enemies(LocalPlayer.Transform.position, Sees).Count;
        KelvinRevive.Prepare();
        _ = KelvinBook.Read(new KelvinBook().ToString()).Favourite;
        return true;
    }

    public void Reset()
    {
        Safe.Reset();
        Leave();
        Falls.Reset();
        KelvinRevive.Reset();
        KelvinJobs.Reset();
        KelvinScreen.CloseNow();
        People.Clear();
        Keys.Clear();
        Enemies.Clear();
        Lines.Clear();
        Book = new KelvinBook();
        _readFrom = null;
        _shown = null;
        _wasDown = Watching = false;
        _hurtAt = _hitByPlayerAt = _runsUntil = 0f;
        _fightSeen = -1f;
        _nextThought = _nextPeople = _nextEnemies = _nextFeel = _nextSave = 0f;
    }

    public void Update(float now)
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld)
            return;
        Doing = "is pulled";
        KelvinRevive.Follow();
        Doing = "window";
        KelvinScreen.Update();
        if (now < _nextThought)
            return;
        _nextThought = now + ThinkEvery;
        Doing = "shows a message";
        ShowNews();
        if (BoltNetwork.isClient || Time.timeScale == 0f)
            return;
        if (!On)
        {
            if (Body != null)
                Leave();
            return;
        }

        if (VailWorldSimulation._instance == null || VailWorldSimulation._instance.IsPaused)
            return;
        if (_readFrom != Worlds.Data)
        {
            _readFrom = Worlds.Data;
            Falls.Read(Worlds.Data.Parts.GetValueOrDefault(FallsName));
            Book = KelvinBook.Read(Worlds.Data.Parts.GetValueOrDefault(DataName));
            KelvinJobs.Read();
        }

        if (now >= _nextPeople)
        {
            _nextPeople = now + PeopleEvery;
            Doing = "players";
            FindPeople();
        }

        if (Find(now))
            Live(now);
        if (now < _nextSave || !Book.Changed)
            return;
        _nextSave = now + SaveEvery;
        Book.Changed = false;
        Worlds.Data.Parts[DataName] = Book.ToString();
    }

    private void Live(float now)
    {
        if (Orders._injuredState != Robby.InjuredState.None)
        {
            // After the crash, or as a prisoner.
            KelvinRevive.Stop("he is hurt himself");
            return;
        }

        if (now >= _nextEnemies)
        {
            _nextEnemies = now + EnemiesEvery;
            Doing = "enemies";
            Enemies = Wild.Enemies(Body.transform.position, Sees);
        }

        Doing = "health";
        Falls.Update(Body, now);
        if (Falls.Down != _wasDown)
            FellOrStoodUp();
        if (Falls.Down || Body.IsDead())
        {
            KelvinRevive.Stop("he is down");
            return;
        }

        if (now >= _nextFeel)
        {
            _nextFeel = now + PeopleEvery;
            Doing = "feelings";
            Feel(now);
        }

        Doing = "first aid";
        if (KelvinRevive.Update(Body, now, ThinkEvery))
            return;
        Doing = "runs to a player";
        if (Runs(now))
            return;
        Doing = "work";
        KelvinJobs.Update(Body, Orders, now);
    }

    private bool Find(float now)
    {
        var actor = VailActorManager.FindActiveActor(VailActorTypeId.Robby);
        if (actor == null || !actor.isActiveAndEnabled)
        {
            if (Body != null)
                Leave();
            return false;
        }

        if (Body != null && Body.Pointer == actor.Pointer && Orders != null)
            return true;
        Leave();
        Doing = "meet him";
        var orders = KelvinOrders.Of(actor);
        if (orders == null)
            return false;
        (Body, Orders) = (actor, orders);
        (_fear, _anger) = (Wild.StatOf(actor, "FearStat"), Wild.StatOf(actor, "AngerStat"));
        Falls.Meet(actor, now);
        _wasDown = Falls.Down;
        Creatures.Hold(actor, May);
        CoreLog.Info(FormattableString.Invariant($"kelvin: near, state {actor.GetState()?._name}, health {actor.GetHealth():0} of {actor.GetMaxHealth():0}, courage {Book.Courage:0}"));
        return true;
    }

    private static void Leave()
    {
        KelvinRevive.Stop("he is gone");
        if (Body is { } body)
            Creatures.Free(body.Pointer);
        (Body, Orders) = (null, null);
        Enemies.Clear();
        _runsUntil = 0f;
    }

    private static void FindPeople()
    {
        People.Clear();
        foreach (var location in PlayerLocation._players)
        {
            if (location == null || (Body != null && location.AreaMask != (int)Body.AreaMask))
                continue;
            var dying = Virginia.IsDying(location.gameObject);
            if (!dying && !location.IsActive)
                continue;
            if (!Keys.TryGetValue(location.Pointer, out var key))
            {
                key = Tribes.KeyOf(location);
                if (key == null)
                    continue;
                Keys[location.Pointer] = key;
            }

            People.Add(new Person { Key = key, Location = location, Position = location.transform.position, Dying = dying });
        }
    }

    /// <summary>The player this order or hit came from.</summary>
    private static Person PersonAt(Transform from) => from == null ? null : People.MinBy(p => Vector3.Distance(p.Position, from.position));

    private static Person Nearest(Vector3 place) => People.Where(p => !p.Dying).MinBy(p => Vector3.Distance(p.Position, place));

    /// <summary>Metres from a place to the nearest enemy.</summary>
    public static float EnemyFrom(Vector3 place) => Enemies.Count == 0 ? 999f : Enemies.Min(e => Vector3.Distance(e.Place, place));

    // ---- feelings ----

    private void FellOrStoodUp()
    {
        _wasDown = Falls.Down;
        if (_wasDown)
        {
            Book.Encourage(-8f);
            return;
        }

        var helper = Nearest(Body.transform.position);
        if (helper == null || Vector3.Distance(helper.Position, Body.transform.position) > 4f)
            return;
        Book.Like(helper.Key, 10f);
        Book.Encourage(4f);
        Note($"helped up, likes that player {Book.Likes(helper.Key):0} now");
    }

    private void Feel(float now)
    {
        var place = Body.transform.position;
        var enemy = EnemyFrom(place);
        if (_fear is { } fear && KelvinRules.FearCap(Book.Courage) is { } cap && fear._currentValue > cap)
            fear._currentValue = cap;
        if (_anger is { } anger && KelvinRules.HitsBack(Book.Courage, enemy) && anger._currentValue < 20f)
            anger._currentValue = 20f;
        if (enemy < FightNear)
        {
            _fightSeen = now;
        }
        else if (_fightSeen >= 0f && now - _fightSeen > FightOver)
        {
            _fightSeen = -1f;
            Book.Encourage(1.5f);
            Note($"lived through a fight, courage {Book.Courage:0}");
        }

        if (Book.Used < 100f && Peace.Friends.Any(f => f.Bond >= Bond.Tolerated && Vector3.Distance(f.Position, place) < FriendsNear))
            Book.GetUsed(0.15f);
    }

    /// <summary>Not brave enough to stay, too brave to cower: he runs to somebody who can protect him.</summary>
    private static bool Runs(float now)
    {
        if (now < _runsUntil)
            return true;
        if (_runsUntil > 0f)
        {
            _runsUntil = 0f;
            Note("is with a player");
        }

        var place = Body.transform.position;
        var enemy = EnemyFrom(place);
        if (enemy > FightNear || Hindered(Body))
            return false;
        var to = People.Where(p => !p.Dying).MinBy(p => KelvinRules.Prefers(Vector3.Distance(p.Position, place), Book.Likes(p.Key)));
        if (to == null || !KelvinRules.RunsToPlayer(Book.Courage, enemy, Vector3.Distance(to.Position, place)))
            return false;
        _runsUntil = now + RunsFor;
        Creatures.Follow(Body, to.Location.transform, 5f, 3f, "kelvin");
        Count.Runs++;
        Note(FormattableString.Invariant($"runs to a player, enemy {enemy:0} m, player {Vector3.Distance(to.Position, place):0} m"));
        return true;
    }

    // ---- what he may begin ----

    /// <summary>He is hit, falls, burns or lies. Not as wide as for cannibals: waiting for a player's orders is as urgent to him, in the game's numbers, as an explosion.</summary>
    public static bool Hindered(VailActor actor) => Hindrance(actor) != null;

    /// <summary>What it is, null when he can do as he is told.</summary>
    public static string Hindrance(VailActor actor)
    {
        if (LegShots.IsFalling(actor) || actor.IsDying())
            return "falls or lies";
        return actor.GetActiveGroup() is { } group && group != null && IsForced(group) ? group._name : null;
    }

    private static bool IsForced(Group group) => group._priorityValue?._id == "Critical" || (group._name ?? "").Contains("Explosion");

    private static readonly string[] Scared = { "Combat", "Cower", "Flee", "Enem", "Hide", "Attack" };

    private static bool May(VailActor actor, Group group, Thought thought)
    {
        if (!On || Falls.Down)
            return true;
        if (KelvinRevive.Busy && KelvinRevive.Sits(thought))
            return true;
        if (KelvinRevive.Busy || Time.realtimeSinceStartup < _runsUntil)
            return IsForced(group) || Creatures.Refuse(actor, group, 1.5f);
        // Used to them: he is not afraid of friends.
        if (Book.Used >= KelvinRules.UsedToThem && group._priorityValue?._id != "Critical" && Scared.Any((group._name ?? "").Contains) && Creatures.About?.TryCast<MonoBehaviourStimuli>() is { } about &&
            about != null && about.ParentActor is { } other && other != null && Peace.IsCalm(other))
        {
            Count.Accepted++;
            return Creatures.Refuse(actor, group);
        }

        return true;
    }

    // ---- patches ----

    private static bool IsHim(VailActor actor) => Body != null && On && actor.Pointer == Body.Pointer;

    private static bool BeforeDamage(VailActor __instance, ref float damage, ref bool __result)
    {
        if (!IsHim(__instance))
            return true;
        try
        {
            if (damage > 0f)
                _hurtAt = Time.realtimeSinceStartup;
            if (Settings.KelvinCanDie.Value || Falls.Takes(__instance, ref damage))
                return true;
            __result = false;
            return false;
        }
        catch (Exception e)
        {
            Failed(e);
            return true;
        }
    }

    private static bool BeforeDeath(VailActor __instance)
    {
        if (!IsHim(__instance) || Settings.KelvinCanDie.Value)
            return true;
        Falls.Saved();
        return false;
    }

    private static void AfterRevive(VailActor __instance)
    {
        if (IsHim(__instance))
            Falls.Revived();
    }

    /// <summary>A player hits Kelvin or Virginia: he remembers it, and so do allies who see it.</summary>
    private static void BeforeHit(VailActor __instance, MonoBehaviourStimuli sourceStimuli, bool fromPlayer)
    {
        if (!fromPlayer || !On || __instance.TypeId is not (VailActorTypeId.Robby or VailActorTypeId.Virginia))
            return;
        var now = Time.realtimeSinceStartup;
        if (now - _hitByPlayerAt < 3f)
            return;
        _hitByPlayerAt = now;
        try
        {
            Peace.HurtCompanion(__instance.transform.position);
            if (!IsHim(__instance) || PersonAt(sourceStimuli == null ? null : sourceStimuli.transform) is not { } who)
                return;
            Book.Like(who.Key, -15f);
            Book.Encourage(-3f);
            Note($"was hit by a player, likes that player {Book.Likes(who.Key):0} now");
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    private static bool BeforeOrder(Robby __instance, Robby.OrderType orderType, Transform fromPlayer)
    {
        if (Body == null || !On || Orders == null || __instance.Pointer != Orders.Pointer)
            return true;
        try
        {
            if (Kidnapping.HasHim)
            {
                Note($"order {orderType} refused, he is a prisoner");
                return false;
            }

            KelvinJobs.Ordered(orderType);
            Note($"order {orderType}");
        }
        catch (Exception e)
        {
            Failed(e);
        }

        return true;
    }

    /// <summary>Work he finished makes him better at it and less tired.</summary>
    private static void BeforeCompleted(Robby __instance)
    {
        if (Body == null || !On || Orders == null || __instance.Pointer != Orders.Pointer)
            return;
        try
        {
            var order = __instance._activeOrder?._order;
            if (order == null)
                return;
            Skill? skill = order.TryCast<Robby.RobbyGetOrder>() != null ? Skill.Carrying : order.TryCast<Robby.RobbyMaintainOrder>() != null || order.TryCast<Robby.RobbyBuildOrder>() != null ? Skill.Repairs : null;
            if (skill is { } learned)
                Practise(learned);
            Book.Encourage(0.3f);
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    public static void Practise(Skill skill)
    {
        if (Book.Practise(skill))
            Tell($"Kelvin got better at {skill switch { Skill.Trees => "cutting trees", Skill.Carrying => "bringing things", Skill.Repairs => "repairs", _ => "helping people up" }}.");
        if (KelvinRules.EnergyBack(Book.Level(skill)) is var more and > 0f && Wild.StatOf(Body, "EnergyStat") is { } energy)
            energy._currentValue = Math.Min(energy._max, energy._currentValue + more);
    }

    private static void AfterHelpUp(Robby __instance, Transform helpingPlayer)
    {
        if (!On || Orders == null || __instance.Pointer != Orders.Pointer || PersonAt(helpingPlayer) is not { } who)
            return;
        Book.Like(who.Key, 10f);
        Book.Encourage(4f);
        Kidnapping.HelpedUp(who);
    }

    private static void AfterCanChop(Robby __instance, Sons.TerrainDetail.WorldObjectLocator treeWo, ref bool __result)
    {
        if (!__result || !On || treeWo == null)
            return;
        var start = Stopwatch.GetTimestamp();
        try
        {
            if (KelvinJobs.Spares(treeWo.Pointer, treeWo._position))
                __result = false;
        }
        catch (Exception e)
        {
            Failed(e);
        }

        _hooked += Stopwatch.GetTimestamp() - start;
    }

    /// <summary>With practice some blows of his axe count twice.</summary>
    private static void BeforeBlow(RobbyClearTreeStimuli __instance, string param)
    {
        if (!On || param != "hitTree")
            return;
        var most = RobbyClearTreeStimuli.HitsToFellTree;
        if (__instance._hits + 2 < most && UnityEngine.Random.value < KelvinRules.DoubleBlow(Book.Level(Skill.Trees)))
        {
            __instance._hits++;
            Count.Doubles++;
        }

        if (__instance._hits + 1 >= most && Body != null)
            Practise(Skill.Trees);
    }

    private static void Failed(Exception e)
    {
        CoreLog.Fail($"kelvin: {e}");
        if (Safe.Error(Time.realtimeSinceStartup))
            CoreLog.Fail("kelvin: too many errors, as in the game until the main menu");
    }

    // ---- news for every player ----

    public static void Tell(string news)
    {
        CoreLog.Info($"kelvin: {news}");
        // The number makes the same news new again.
        var last = Session.State.Get(SharedName)?.Split('|')[0];
        Session.State.Set(SharedName, $"{(int.TryParse(last, out var number) ? number + 1 : 1)}|{news}");
    }

    private void ShowNews()
    {
        var news = Session.State.Get(SharedName);
        if (news == _shown)
            return;
        // What happened before this player came is over.
        var first = _shown == null && BoltNetwork.isClient;
        _shown = news;
        var text = news?.Split('|', 2).ElementAtOrDefault(1);
        if (first || string.IsNullOrEmpty(text) || (text == HelpingText && !(NearMe() < 10f)))
            return;
        SonsTools.ShowMessage(text, 6f);
    }

    /// <summary>Metres from this player to him, null when he has no body here.</summary>
    public static float? NearMe()
    {
        var him = Body != null ? Body : VailActorManager.FindActiveActor(VailActorTypeId.Robby);
        return him == null ? null : Vector3.Distance(him.transform.position, LocalPlayer.Transform.position);
    }

    public static void Note(string text)
    {
        if (!Watching)
            return;
        CoreLog.Info($"kelvin: {text}");
        Lines.Enqueue(text);
        if (Lines.Count > MostLines)
            Lines.Dequeue();
    }

    // ---- tests ----

    internal static class Count
    {
        public static int Runs, Accepted, Doubles, Spared, Aided, Pulled, Broken;

        public static void Reset() => Runs = Accepted = Doubles = Spared = Aided = Pulled = Broken = 0;

        public static string Text => $"ran to a player {Runs}, stayed calm with friends {Accepted}, double blows {Doubles}, trees spared {Spared}, helped up {Aided}, pulled away {Pulled}, broken off {Broken}";
    }

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (words.FirstOrDefault())
        {
            case "window":
                return KelvinScreen.Test(string.Join(' ', words.Skip(1)));
            case "list":
                return $"INFO {KelvinJobs.Describe()}";
        }

        if (BoltNetwork.isClient)
            return "FAIL only the host knows";
        switch (words.FirstOrDefault())
        {
            case "on" or "off":
                Settings.Kelvin.Value = words[0] == "on";
                return $"PASS Kelvin: {words[0]}";
            case "watch":
                Watching = true;
                Lines.Clear();
                Count.Reset();
                return On ? "PASS what he does is in the log now" : $"FAIL off: patched {_patched}, setting {Settings.Kelvin.Value}, too many errors {Safe.Off}, connection {Session.Ready}";
            case "last":
                return $"INFO {string.Join(" | ", Lines.TakeLast(6))}";
            case "courage" when words.Length == 2 && float.TryParse(words[1], out var courage):
                Book.Encourage(courage - Book.Courage);
                return $"PASS courage {Book.Courage:0}";
            case "used" when words.Length == 2 && float.TryParse(words[1], out var used):
                Book.GetUsed(used - Book.Used);
                return $"PASS used to friendly cannibals {Book.Used:0}";
            case "skill" when words.Length == 3 && Enum.TryParse<Skill>(words[1], true, out var skill) && int.TryParse(words[2], out var done):
                Book.SetDone(skill, done);
                return $"PASS {skill} level {Book.Level(skill)}";
            case "saved":
                Worlds.Data.Parts[DataName] = Book.ToString();
                return KelvinBook.Read(Worlds.Data.Parts[DataName]).ToString() == Book.ToString() ? $"PASS {Book}" : "FAIL what is saved is not what he knows";
        }

        if (!On)
            return "INFO switched off, he is as in the game";
        if (Body == null)
            return "FAIL he is not near a player";
        var state = Body.GetState()?._name;
        switch (words.FirstOrDefault())
        {
            case "status":
                return FormattableString.Invariant($"INFO state {state}, health {Body.GetHealth():0} of {Body.GetMaxHealth():0}, {Falls.Describe()}, fear {Wild.StatOf(Body, "FearStat")?._currentValue ?? -1f:0}, courage {Book.Courage:0}, used to friends {Book.Used:0}, levels {string.Join(", ", Enum.GetValues<Skill>().Select(s => $"{s} {Book.Level(s)}"))}, likes {string.Join(", ", People.Select(p => $"{Book.Likes(p.Key):0}"))}, {KelvinRevive.Describe()}, {KelvinJobs.Describe()}, enemies {Enemies.Count}, {Count.Text}");
            case "knock":
                Falls.Saved();
                return "PASS he goes down at the next look";
            case "down":
                return $"{(Falls.Down && !Body.IsDead() && state == "Dying" ? "PASS" : "FAIL")} state {state}, {Falls.Describe()}";
            case "up":
                return $"{(!Falls.Down && !Body.IsDead() && state != "Dying" && Orders._injuredState == Robby.InjuredState.None ? "PASS" : "FAIL")} state {state}, {Falls.Describe()}";
            case "beside":
                LocalPlayer.Transform.position = Body.transform.position + Body.transform.forward * 1.2f + Vector3.up * 0.5f;
                return "PASS the player stands next to him";
            case "patient":
                return KelvinRevive.Pretend(words.Contains("away"));
            case "nopatient":
                return KelvinRevive.PretendOver();
            case "helpsits":
                return KelvinRevive.TestSits();
            case "aids" when words.Length == 2 && Enum.TryParse<Aid>(words[1], true, out var step):
                return $"{(KelvinRevive.Step == step ? "PASS" : "FAIL")} {KelvinRevive.Describe()}";
            case "aided" or "pulled" or "broken" or "ran" or "accepts" or "spared" or "doubles":
                var count = words[0] switch { "aided" => Count.Aided, "pulled" => Count.Pulled, "broken" => Count.Broken, "ran" => Count.Runs, "accepts" => Count.Accepted, "spared" => Count.Spared, _ => Count.Doubles };
                return $"{(count >= (words.Length > 1 && int.TryParse(words[1], out var least) ? least : 1) ? "PASS" : "FAIL")} {Count.Text}";
            case "calm":
                return FormattableString.Invariant($"{(Wild.StatOf(Body, "FearStat") is { } fear && fear._currentValue <= (KelvinRules.FearCap(Book.Courage) ?? 100f) + 3f ? "PASS" : "FAIL")} fear {Wild.StatOf(Body, "FearStat")?._currentValue ?? -1f:0}, most {KelvinRules.FearCap(Book.Courage) ?? 100f:0}, state {state}");
            case "jobs":
                return KelvinJobs.Test(words.Skip(1).ToArray());
            case "trees":
                return KelvinJobs.TestTrees();
            default:
                return "FAIL core kelvin status, on, off, watch, last, courage 60, used 50, skill trees 50, saved, knock, down, up, beside, patient, patient away, nopatient, aids helps, helpsits, aided, pulled, broken, ran, accepts, spared, doubles, calm, trees, list, jobs options, jobs add get 0 3, jobs start, jobs stop, jobs clear, jobs runs, jobs at 1, jobs done, jobs idle, window open, window press X, window close";
        }
    }
}
