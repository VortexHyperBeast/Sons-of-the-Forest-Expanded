using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using Sons.Animation.Mae;
using Sons.Multiplayer;
using Sons.StatSystem;
using Sons.Weapon;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Virginia fights with the guns she was given, goes down instead of dying, and guards a player on the ground.
/// The host decides everything; the other PCs only get a message. The rules are in <see cref="VirginiaRules"/> and <see cref="Fall"/>.
/// </summary>
internal sealed class Virginia : IFeature
{
    private const string DataName = "virginia";
    private const string SharedName = "virginia";
    private const float ThinkEvery = 0.25f;
    private const float PlayersEvery = 0.5f;
    private const int MostLines = 60;

    public static readonly Type[] GameTypes =
    {
        typeof(RangedWeapon), typeof(PlayerStimuli), typeof(IStimuli), typeof(MoveToParams), typeof(SpeedRangeSet), typeof(VailController), typeof(StateSet),
        typeof(Group), typeof(Thought), typeof(MaeSequence), typeof(VailActor.ActiveStimuliInfo), typeof(Stat), typeof(InterruptReason),
    };

    /// <summary>A player in her part of the world, looked at twice a second.</summary>
    internal readonly record struct Player(Vector3 Position, bool Dying);

    private static readonly SafeMode Safe = new();
    private static readonly Queue<string> Lines = new();
    private static bool _patched;

    private readonly VirginiaFight _fight = new();
    private readonly VirginiaGuard _guard = new();
    private readonly VirginiaPose _pose = new();
    private const string HelpingText = "Helping Virginia up...";
    private const float HelpingSeen = 10f;

    private const string UneasyText = "Virginia is uneasy. Something is coming.";
    private const float UneasySeen = 60f;
    private const float FeelsEvery = 2f;

    private static int _warnings;
    private static float _warnedAt = -VirginiaRules.FeelsAgain;
    private float _nextFeeling;

    private const string DyingText = "Virginia is on the ground. If you keep hitting her, she dies for good.";
    private const float FightNear = 25f;
    private static readonly LastHits LastHits = new();
    private static bool _wasDown;
    private static bool _dies;
    private static readonly Dictionary<int, float> Distances = new();
    private static bool _testUnhurt;
    private static float? _testLiking;
    private static int _deaths;
    private static int _deathsByPlayers;
    private float _nextThought;
    private float _nextPlayers;
    private WorldData _readFrom;
    private string _shown;
    private bool _wasOn;

    public string Name => "virginia";
    public float Rest => VirginiaOrder.IsMeant || VirginiaOrder.IsStaring || _dies || _fight.IsBusy ? 0f : 0.1f;
    public string Doing { get; private set; } = "";

    /// <summary>Her body, null while no player is near or on a guest.</summary>
    public static VailActor Body { get; private set; }

    public static CompanionFall Falls { get; } = new(new CompanionFall.Companion
    {
        Name = "Virginia", Him = "her", Himself = "herself", FullHealth = VirginiaRules.MaxHealth, CanDie = () => false, Tell = Tell, Note = Note,
        Save = text => Worlds.Data.Parts[DataName] = text,
        HelperNear = (place, reach) => Players.Any(p => !p.Dying && Vector3.Distance(p.Position, place) < reach),
    });

    public static List<Player> Players { get; } = new();

    /// <summary>Only tests switch it on: every shot and decision in the log.</summary>
    public static bool Watching { get; private set; }

    public static bool On => _patched && !Safe.Off && Settings.Virginia.Value && Session.Ready && !BoltNetwork.isClient;

    /// <summary>By hand, so that a changed game only costs this feature.</summary>
    public static void Patch(HarmonyLib.Harmony harmony)
    {
        try
        {
            Patch(harmony, typeof(RangedWeapon), nameof(RangedWeapon.Sons_Ai_Vail_IVailRangedWeapon_Shoot), nameof(BeforeShot), null);
            Patch(harmony, typeof(VailActor), nameof(VailActor.DamageActor), nameof(BeforeDamage), null);
            Patch(harmony, typeof(VailActor), nameof(VailActor.OnDeath), nameof(BeforeDeath), null);
            Patch(harmony, typeof(VailActor), nameof(VailActor.ServerProcessImpact), nameof(BeforeHit), null);
            Patch(harmony, typeof(VailActor), nameof(VailActor.Revive), null, nameof(AfterRevive));
            _patched = true;
        }
        catch (Exception e)
        {
            CoreLog.Fail($"virginia: stays as in the game: {e}");
        }
    }

    private static void Patch(HarmonyLib.Harmony harmony, Type type, string method, string before, string after)
    {
        HarmonyMethod Mine(string name) => name == null ? null : new HarmonyMethod(typeof(Virginia).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));
        harmony.Patch(AccessTools.Method(type, method) ?? throw new MissingMethodException(type.Name, method), Mine(before), Mine(after));
    }

    /// <summary>The first look at the characters is slow.</summary>
    public bool Prepare()
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld || !MapArt.Ready())
            return false;
        WarmMessage();
        VirginiaOrder.Build();
        if (BoltNetwork.isClient)
        {
            _pose.Warm();
            return true;
        }

        FindPlayers();
        _fight.Warm();
        Falls.Warm();
        _ = new MoveToParams { Speeds = SpeedRangeSet.Convert(1f) };
        return true;
    }

    public void Reset()
    {
        Safe.Reset();
        Leave();
        Falls.Reset();
        _pose.Reset();
        VirginiaOrder.Reset();
        _wasOn = _dies = _wasDown = false;
        Players.Clear();
        Lines.Clear();
        _readFrom = null;
        _shown = null;
        Watching = false;
        _testLiking = null;
        _testUnhurt = VirginiaFight.TestBody = false;
        Distances.Clear();
        VirginiaFight.Magazines.Reset();
        (_warnings, _warnedAt, _nextFeeling) = (0, -VirginiaRules.FeelsAgain, 0f);
    }

    public void Update(float now)
    {
        if (Session.Ready)
        {
            Doing = "order";
            VirginiaOrder.Update(now);
        }

        if (Body != null && On && !Falls.Down)
        {
            Doing = "turns";
            _fight.Turn(Time.deltaTime, now);
        }

        if (now < _nextThought)
            return;
        _nextThought = now + ThinkEvery;
        if (!Session.Ready || !LocalPlayer.IsInWorld)
            return;
        Doing = "shows a message";
        ShowNews();
        if (BoltNetwork.isClient && Settings.Virginia.Value)
        {
            Doing = "pose";
            _pose.Update(now);
        }

        if (BoltNetwork.isClient || Time.timeScale == 0f)
            return;
        if (On != _wasOn)
        {
            _wasOn = On;
            VirginiaOrder.Publish();
        }

        if (!On)
        {
            Leave();
            return;
        }

        if (VailWorldSimulation._instance == null || VailWorldSimulation._instance.IsPaused)
            return;
        if (_readFrom != Worlds.Data)
        {
            _readFrom = Worlds.Data;
            Falls.Read(Worlds.Data.Parts.TryGetValue(DataName, out var text) ? text : null);
            VirginiaOrder.Read();
        }

        if (!Find(now))
            return;
        if (now >= _nextPlayers)
        {
            _nextPlayers = now + PlayersEvery;
            Doing = "players";
            FindPlayers();
        }

        Doing = "health";
        if (_dies && !Body.IsDead())
            Die();
        if (Body.IsDead())
        {
            _guard.Stop("she is dead");
            _fight.Leave();
            return;
        }

        Falls.Update(Body, now);
        if (Falls.Down && !_wasDown)
            LastHits.Fell(now);
        _wasDown = Falls.Down;
        if (Falls.Down)
        {
            _guard.Stop("she is down");
            _fight.GoDown();
            return;
        }

        if (now >= _nextFeeling)
        {
            _nextFeeling = now + FeelsEvery;
            Doing = "feels enemies";
            Feel(now);
        }

        Doing = "guard";
        var walking = _guard.Update(Body, _fight, now);
        Doing = "fight";
        _fight.Update(Body, walking ? null : _guard.Downed, walking, now);
    }

    /// <summary>Hostile ones who are after somebody, but not here yet.</summary>
    private static void Feel(float now)
    {
        if (now - _warnedAt < VirginiaRules.FeelsAgain)
            return;
        var place = Body.transform.position;
        if (!VirginiaRules.IsUneasy(Coming(place)))
            return;
        _warnedAt = now;
        _warnings++;
        Tell(UneasyText);
    }

    /// <summary>How far those are who fight or run here in anger. Far away the game often takes them out of the fight, and they come all the same.</summary>
    private static List<float> Coming(Vector3 place)
    {
        var coming = new List<float>();
        var seen = new Dictionary<int, float>();
        foreach (var actor in VailActorManager.GetActiveActors())
        {
            if (actor == null || actor.ClassId is not (VailActorClassId.Cannibal or VailActorClassId.Creepy) || actor.IsDead())
                continue;
            var distance = Vector3.Distance(actor.transform.position, place);
            if (distance > VirginiaRules.FeelsUntil + 10f || Peace.IsCalm(actor) || Tribes.RunsHome(actor))
                continue;
            seen[actor.UniqueId] = distance;
            float? before = Distances.TryGetValue(actor.UniqueId, out var was) ? was : null;
            if (actor.IsInCombatAwareState() || (before - distance > 0f && VirginiaRules.Comes(before, distance, Wild.StatOf(actor, "AngerStat")?._currentValue ?? 0f)))
                coming.Add(distance);
        }

        Distances.Clear();
        foreach (var (id, distance) in seen)
            Distances[id] = distance;
        return coming;
    }

    private bool Find(float now)
    {
        Doing = "looks for her";
        var actor = VailActorManager.FindActiveActor(VailActorTypeId.Virginia);
        if (actor == null || !actor.isActiveAndEnabled)
        {
            if (Body != null)
                Leave();
            return false;
        }

        if (Body != null && Body.Pointer == actor.Pointer)
            return true;
        Leave();
        Body = actor;
        Doing = "meet her";
        Falls.Meet(actor, now);
        _fight.Meet(actor, now);
        CoreLog.Info(FormattableString.Invariant($"virginia: near, state {actor.GetState()?._name}, health {actor.GetHealth():0} of {actor.GetMaxHealth():0}, likes the players {Trust(actor)}, {_fight.Describe(actor)}"));
        return true;
    }

    private void Leave()
    {
        _guard.Stop("she is gone");
        _fight.Leave();
        Body = null;
    }

    private static void FindPlayers()
    {
        Players.Clear();
        var her = Body;
        foreach (var location in Endnight.Utilities.PlayerLocation._players)
        {
            if (location == null || (her != null && location.AreaMask != (int)her.AreaMask))
                continue;
            var dying = IsDying(location.gameObject);
            if (dying || location.IsActive)
                Players.Add(new Player(location.transform.position, dying));
        }
    }

    /// <summary>In a multiplayer game every player tells the others about it. Alone there is nobody who could help.</summary>
    internal static bool IsDying(GameObject player)
    {
        if (!BoltNetwork.isRunning)
            return false;
        var entity = player.GetComponentInParent<BoltEntity>();
        return entity != null && entity.isAttached && entity.StateIs<IPlayerState>() && entity.GetState<IPlayerState>().Dying == 1;
    }

    /// <summary>How much she likes the players, from -1 to 1. One value for all of them, the world keeps it.</summary>
    public static float Liking => _testLiking ?? (Body == null ? 0f : LikingOf(Body));

    public static float LikingOf(VailActor actor) => actor.GetWorldSimActor()?.GetSentimentFactor(Il2CppType.Of<PlayerStimuli>()) ?? 0f;

    public static int Trust(VailActor actor) => actor.GetWorldSimActor()?.GetPlayerSentimentLevel() ?? 0;

    public static void Walk(VailActor actor, Vector3 to, float speed, float stopAt)
    {
        if (actor._waitingForPath)
            actor.CancelFindPath();
        Orders.Told(actor, "virginia", $"walk to {to.x:0} {to.y:0} {to.z:0}");
        actor.InterruptCurrentAction(InterruptReason.Unknown);
        actor.SetupMoveToWorld(new MoveToParams { Speeds = SpeedRangeSet.Convert(speed), StopMinDistance = stopAt, StopMaxDistance = stopAt, MaxPathEndDistance = 5f }, to);
    }

    // ---- news for every player ----

    public static void Tell(string news)
    {
        CoreLog.Info($"virginia: {news}");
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
        if (first || string.IsNullOrEmpty(text) || (text == HelpingText && !NearHer(HelpingSeen)) || (text == UneasyText && !NearHer(UneasySeen)))
            return;
        SonsTools.ShowMessage(text, 6f);
    }

    /// <summary>The game makes a new box for every message, so whoever is far away need not see every step.</summary>
    private static bool NearHer(float within)
    {
        var her = VailActorManager.FindActiveActor(VailActorTypeId.Virginia);
        return her != null && Vector3.Distance(her.transform.position, LocalPlayer.Transform.position) < within;
    }

    /// <summary>The first box costs twice as much as the next ones: make one while loading and throw it away.</summary>
    private static void WarmMessage()
    {
        var box = HudGui._instance == null ? null : HudGui._instance._generalMessageView;
        if (box != null)
            UnityEngine.Object.Destroy(UnityEngine.Object.Instantiate(box));
    }

    // ---- patches ----

    private static bool IsHer(VailActor actor) => Body != null && On && actor.Pointer == Body.Pointer;

    /// <summary>Did Virginia fire this? Her bullets may come without a sender.</summary>
    public static bool IsHers(MonoBehaviourStimuli source, VailActor victim)
    {
        if (Body == null || !On)
            return false;
        if (source == null)
            return VirginiaFight.JustShotAt(victim);
        var shooter = source.ParentActor;
        if (shooter == null)
            shooter = source.GetComponentInParent<VailActor>();
        return shooter != null && shooter.Pointer == Body.Pointer;
    }

    public static float FromPlayer(VailActor victim, float damage) => IsHer(victim) ? damage * VirginiaRules.FriendlyFire : damage;

    private static bool BeforeShot(RangedWeapon __instance, ref Vector3 targetPos, ref Vector3 targetVel, Vector3 forwardDir)
    {
        if (Body == null || !On)
            return true;
        try
        {
            return VirginiaFight.Aim(__instance, ref targetPos, ref targetVel, forwardDir);
        }
        catch (Exception e)
        {
            Failed(e);
            return true;
        }
    }

    private static bool BeforeDamage(VailActor __instance, ref float damage, ref bool __result)
    {
        if (!IsHer(__instance) || _dies || __instance.IsDead())
            return true;
        try
        {
            if (!_testUnhurt && Falls.Takes(__instance, ref damage))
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

    /// <summary>The last safety net: whatever tried to kill her, she only goes down.</summary>
    private static bool BeforeDeath(VailActor __instance)
    {
        if (!IsHer(__instance) || _dies || __instance.IsDead())
            return true;
        Falls.Saved();
        return false;
    }

    /// <summary>
    /// Every hit of every player ends here, on the host. While she stands, players only bring her down. On the ground a player can kill her,
    /// but only on purpose: <see cref="LastHits"/>. Explosions and traps are never meant for her.
    /// </summary>
    private static void BeforeHit(VailActor __instance, ImpactType impactType, bool fromPlayer, bool fromPlayerTrap)
    {
        if (!fromPlayer || fromPlayerTrap || impactType == ImpactType.Explosion || !IsHer(__instance) || !Falls.Down || _dies)
            return;
        try
        {
            if (!LastHits.Hit(Time.realtimeSinceStartup, Wild.Enemies(__instance.transform.position, FightNear).Count > 0))
                return;
            CoreLog.Info($"virginia: hit by a player on the ground, {LastHits.Count} of {LastHits.Needed}");
            if (LastHits.Count == 1)
                Tell(DyingText);
            // Not in the middle of the hit: at the next look.
            _dies = LastHits.Count >= LastHits.Needed;
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    /// <summary>The game's own death: it tells the guests, and the world remembers it.</summary>
    private static void Die()
    {
        Falls.Leave();
        Orders.Told(Body, "virginia", "die");
        Body.DamageActor(Body.GetHealth() + 50f, false);
        if (!Body.IsDead())
            Body.SetCurrentState(State.Dead, false);
        Tell("Virginia is dead. A player killed her.");
        CoreLog.Info($"virginia: killed by a player, dead {Body.IsDead()}, the world knows it: {Sons.Save.GameState.IsVirginiaDead()}");
    }

    private static void AfterRevive(VailActor __instance)
    {
        if (IsHer(__instance))
            Falls.Revived();
    }

    private static void Failed(Exception e)
    {
        CoreLog.Fail($"virginia: {e}");
        if (Safe.Error(Time.realtimeSinceStartup))
            CoreLog.Fail("virginia: too many errors, as in the game until the main menu");
    }

    public static void Note(string text)
    {
        if (!Watching)
            return;
        CoreLog.Info($"virginia: {text}");
        Lines.Enqueue(text);
        if (Lines.Count > MostLines)
            Lines.Dequeue();
    }

    // ---- tests ----

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.FirstOrDefault() == "lies")
            return Lies();
        if (words.FirstOrDefault() == "order")
            return VirginiaOrder.Test(words);
        if (BoltNetwork.isClient)
            return "FAIL only the host knows";
        switch (words.FirstOrDefault())
        {
            case "on" or "off":
                Settings.Virginia.Value = words[0] == "on";
                return $"PASS Virginia fights and gets up again: {words[0]}";
            case "watch":
                Watching = true;
                Lines.Clear();
                VirginiaFight.Count.Reset();
                VirginiaFight.Pace.Reset();
                (_deaths, _deathsByPlayers) = (0, 0);
                VirginiaGuard.Served = 0;
                return On ? "PASS every shot is in the log now" : $"FAIL off: patched {_patched}, setting {Settings.Virginia.Value}, too many errors {Safe.Off}, connection {Session.Ready}";
            case "last":
                return $"INFO {string.Join(" | ", Lines.TakeLast(5))}";
            case "faraway":
                // Everybody who fights near her is further away now, still in the fight, and has to run until she could see him.
                (_warnedAt, _warnings) = (-VirginiaRules.FeelsAgain, 0);
                return Move(54f, 62f, false);
            case "far":
                return Move(22f, 34f, true);
            case "near":
                return Move(5f, 8f, true);
            case "trust" when words.Length == 2:
                // Only for this test: what the world knows stays.
                _testLiking = words[1] switch { "new" => 0f, "full" => 1f, _ => null };
                return words[1] is "new" or "full" or "real" ? $"PASS {Speed()}" : "FAIL core virginia trust new, full or real";
            case "aim" when words.Length == 2:
                VirginiaFight.TestBody = words[1] == "body";
                return words[1] is "body" or "real" ? $"PASS aims {(words[1] == "body" ? "at bodies only" : "as always")}" : "FAIL core virginia aim body or real";
            case "unhurt" when words.Length == 2:
                _testUnhurt = words[1] == "on";
                return words[1] is "on" or "off" ? $"PASS nothing hurts her: {words[1]}" : "FAIL core virginia unhurt on or off";
            case "tally":
                return $"INFO killed since \"watch\": {VirginiaFight.Count.Kills} by her, {_deathsByPlayers} counted for players, {_deaths} in all";
            case "uneasy":
                return $"{(_warnings > 0 ? "PASS" : "FAIL")} warnings before enemies were here: {_warnings}, she is {Falls.Describe()}; near: {Near()}";
            case "guarded":
                return $"{(VirginiaGuard.Served > 0 ? "PASS" : "FAIL")} players she stood guard for until they were no longer on the ground: {VirginiaGuard.Served}";
        }

        if (!Settings.Virginia.Value)
            return "INFO switched off, she is as in the game";
        if (Body == null)
            return "FAIL she is not near a player";
        var count = VirginiaFight.Count;
        switch (words.FirstOrDefault())
        {
            case "status":
                return FormattableString.Invariant($"INFO state {Body.GetState()?._name}, health {Body.GetHealth():0} of {Body.GetMaxHealth():0}, {Falls.Describe()}, order {VirginiaOrder.Describe()}, {VirginiaFight.Seen}, {VirginiaGuard.Seen}, likes the players {Trust(Body)}, {Speed()}, {count}");
            case "groups":
                return VirginiaFight.Groups(Body);
            case "kills" when words.Length == 2 && int.TryParse(words[1], out var wanted):
                return $"{(count.Kills >= wanted ? "PASS" : "FAIL")} {count.Kills} of {wanted} killed by her, {Falls.Describe()}, {count}";
            case "aims":
                return $"{(count.Shots > 0 && count.Aimed * 10 >= count.Shots * 8 ? "PASS" : "FAIL")} {count}";
            case "holds":
                // Without an enemy she would have shot at it proves nothing.
                return $"{(VirginiaOrder.Holds && count.Shots == 0 && count.Spared > 0 ? "PASS" : "FAIL")} order {VirginiaOrder.Describe()}, {count.Spared} s with an enemy she would have shot at, {count.Refused} shots of her own mind stopped, {count}";
            case "pace":
                if (words.Length == 2 && words[1] == "shotgun")
                    return $"{(VirginiaFight.Pace.IsShotgunFast(2.3f) ? "PASS" : "FAIL")} {VirginiaFight.Pace}";
                return $"{(VirginiaFight.Pace.IsFast(0.9f, 1.3f) ? "PASS" : "FAIL")} {VirginiaFight.Pace}";
            case "fit":
                // What frightened her before, being carried here included, would let her run away in the middle of the test.
                if (Wild.StatOf(Body, "FearStat") is { } fear)
                    fear._currentValue = 0f;
                return $"{(Falls.Restore(Body, Time.realtimeSinceStartup) ? "PASS" : "FAIL")} health {Body.GetHealth():0} of {Body.GetMaxHealth():0}, {Falls.Describe()}, state {Body.GetState()?._name}, does \"{Body.GetActiveGroup()?._name}\"";
            case "here":
                var away = Players.Count == 0 ? 999f : Players.Min(p => Vector3.Distance(p.Position, Body.transform.position));
                return FormattableString.Invariant($"{(away < 20f ? "PASS" : "FAIL")} {away:0} m from the nearest player, state {Body.GetState()?._name}, does \"{Body.GetActiveGroup()?._name}\", fear {Wild.StatOf(Body, "FearStat")?._currentValue:0}");
            case "slow":
                return $"{(VirginiaFight.Pace.IsSlow(0.95f, 2f) ? "PASS" : "FAIL")} {VirginiaFight.Pace}";
            case "liked":
                return $"{(_testLiking == null && Liking >= VirginiaRules.FullTrust ? "PASS" : "FAIL")} level {Trust(Body)}, {Speed()}";
            case "reloads":
                return $"{(count.Reloads > 0 ? "PASS" : "FAIL")} {count}, {count.WhileLoading} shots stopped while she reloaded";
            case "guns" when words.Length == 2 && words[1] == "shotgun":
                return $"{(count.Shotgun >= Magazines.Shotgun && count.Reloads > 0 && count.WrongGun == 0 && count.Both == 0 ? "PASS" : "FAIL")} pistol {count.Pistol}, shotgun {count.Shotgun}, reloaded {count.Reloads} times, {count.WhileLoading} shots stopped while she reloaded, at the wrong distance {count.WrongGun}, both guns raised at once {count.Both}";
            case "guns":
                return $"{(count.Pistol > 0 && count.Shotgun > 0 && count.WrongGun == 0 && count.Both == 0 ? "PASS" : "FAIL")} pistol {count.Pistol}, shotgun {count.Shotgun}, at the wrong distance {count.WrongGun}, both guns raised at once {count.Both}, has {VirginiaFight.Carries(Body)}";
            case "dead":
                return $"{(Body.IsDead() && Sons.Save.GameState.IsVirginiaDead() ? "PASS" : "FAIL")} dead {Body.IsDead()}, the world knows it: {Sons.Save.GameState.IsVirginiaDead()}, state {Body.GetState()?._name}";
            case "alive":
                return $"{(!Body.IsDead() && !Sons.Save.GameState.IsVirginiaDead() ? "PASS" : "FAIL")} {Falls.Describe()}, hits on the ground {LastHits.Count} of {LastHits.Needed}";
            case "quiet":
                return $"{(count.Shots == 0 ? "PASS" : "FAIL")} {count}";
            case "down":
                return $"{(Falls.Down && !Body.IsDead() && Body.GetState()?._name == "Dying" ? "PASS" : "FAIL")} state {Body.GetState()?._name}, {Falls.Describe()}";
            case "up":
                return FormattableString.Invariant($"{(!Falls.Down && !Body.IsDead() && Body.GetState()?._name != "Dying" && !Body.IsProne() ? "PASS" : "FAIL")} state {Body.GetState()?._name}, health {Body.GetHealth():0}, lying {Body.IsProne()}, {Falls.Describe()}");
            case "guards":
                return $"{(VirginiaGuard.InPlace ? "PASS" : "FAIL")} {VirginiaGuard.Seen}";
            default:
                return "FAIL core virginia status, on, off, watch, fit, last, groups, kills 2, aims, pace, slow, trust new, aim body, unhurt on, here, far, liked, reloads, tally, guns, near, dead, alive, quiet, holds, order press, down, lies, up, guards, guarded";
        }
    }

    private static string Near()
    {
        if (Body == null)
            return "she has no body";
        var place = Body.transform.position;
        var near = VailActorManager.GetActiveActors().ToArray().Where(a => a != null && a.ClassId is VailActorClassId.Cannibal or VailActorClassId.Creepy && !a.IsDead() && Vector3.Distance(a.transform.position, place) < 100f)
            .Select(a => FormattableString.Invariant($"{a.TypeId} {a.UniqueId} {Vector3.Distance(a.transform.position, place):0} m, {a.GetState()?._name}, in the fight {a.IsInCombatAwareState()}, anger {Wild.StatOf(a, "AngerStat")?._currentValue:0}, at peace {Peace.IsCalm(a)}, runs home {Tribes.RunsHome(a)}"));
        return string.Join("; ", near) is { Length: > 0 } text ? text : "nobody";
    }

    private static string Speed() =>
        FormattableString.Invariant($"likes the players {Liking:0.00}{(_testLiking == null ? "" : " (only for the test)")}, waits {VirginiaRules.ShotWait(false, Liking):0.00} s after a pistol shot, {VirginiaRules.ShotWait(true, Liking):0.00} s after the shotgun, {VirginiaRules.TargetWait(Liking):0.00} s before a new enemy");

    /// <summary>For tests: how much of the work she does. On the host, for every character that dies.</summary>
    public static void SomebodyDied(WorldSimActor who, bool killedByPlayer)
    {
        if (!Watching || who == null || who.ClassId is not (VailActorClassId.Cannibal or VailActorClassId.Creepy))
            return;
        _deaths++;
        if (killedByPlayer)
            _deathsByPlayers++;
    }

    private static string Move(float least, float most, bool inSight)
    {
        if (Body == null)
            return "FAIL she is not near a player";
        var fighting = Wild.Enemies(Body.transform.position, VirginiaRules.FeelsUntil);
        var moved = 0;
        foreach (var (actor, _) in fighting)
        {
            // One try is one direction, and she may stand at a shore.
            Vector3? place = null;
            for (var i = 0; i < (inSight ? 60 : 20) && place == null; i++)
            {
                place = Wild.OnRing(Body.transform.position, least, most);
                if (inSight && place is { } there && !VirginiaFight.CanShootAt(Body, there))
                    place = null;
            }

            if (place == null)
                continue;
            actor.SetPositionAndRotation(place.Value, actor.transform.rotation, true);
            moved++;
        }

        return $"{(moved > 0 && moved == fighting.Count ? "PASS" : "FAIL")} {moved} moved to {least:0} to {most:0} m from her, {fighting.Count} living ones fought near her, order {VirginiaOrder.Describe()}";
    }

    /// <summary>What this PC really shows, host or guest: how high is her head?</summary>
    private static string Lies()
    {
        var her = VailActorManager.FindActiveActor(VailActorTypeId.Virginia);
        if (her == null)
            return "FAIL she is not near a player";
        var head = VirginiaPose.HeadOf(her);
        if (head != null)
        {
            var height = VirginiaPose.Height(her, head);
            return FormattableString.Invariant($"{(height < VirginiaPose.LyingHead ? "PASS" : "FAIL")} her head is {height:0.00} m above the ground, state {her.GetState()?._name}, lying {her.IsProne()}");
        }

        return "FAIL her head was not found";
    }
}
