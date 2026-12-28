using System.Reflection;
using HarmonyLib;
using Sons.Ai.Vail;
using Sons.Gameplay;
using Sons.Gameplay.Traps;
using Sons.Multiplayer;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// When the players have slept, the host resets the sprung traps around them, with the same function of the game as a reset by hand,
/// so everybody sees it and the game saves it. A trap that is set is never touched. Nothing runs while people play:
/// which traps are due is decided once, at waking up, see <see cref="TrapRound"/>.
/// </summary>
internal sealed class Traps : IFeature
{
    private const float RoomForPlayers = 1f;
    private const float WatchFor = 5f;

    public static readonly Type[] GameTypes =
    {
        typeof(SleepingManager), typeof(TrapSaveManager), typeof(BaseTrapController), typeof(SmallAnimalCatcherTrap), typeof(SpinTrap), typeof(GrindTrap),
        typeof(SpearThrowerTrap), typeof(LeafPileTrap), typeof(TripwireExplosiveTrap), typeof(TripwireMolotovTrap), typeof(Sons.Physics.OnTriggerProxy), typeof(VailTypes),
        typeof(Collider), typeof(Physics),
    };

    private static readonly TrapRound Round = new();
    private static readonly Dictionary<int, BaseTrapController> Found = new();
    private static readonly Dictionary<int, TrapSight> Last = new();
    private static readonly List<(BaseTrapController Trap, float Until)> Fresh = new();
    private static bool _patched;
    private static bool _ownReset;
    private static double _asleepAt = double.NaN;
    private static double _slept = -1;

    // For tests.
    private static int _sleeps;
    private static int _resets;
    private static int _wentOff;
    private static string _lastNight = "nobody slept yet";

    public string Name => "traps";
    public float Rest => _slept >= 0 || Fresh.Count > 0 || Found.Count > 0 ? 0f : 0.1f;

    public string Doing { get; private set; } = "";

    public static void Patch(HarmonyLib.Harmony harmony)
    {
        HarmonyMethod Mine(string name) => new(typeof(Traps).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));
        MethodBase Of(string name) => AccessTools.Method(typeof(SleepingManager), name) ?? throw new MissingMethodException(nameof(SleepingManager), name);
        try
        {
            harmony.Patch(Of(nameof(SleepingManager.DoSleepInternal)), Mine(nameof(FallAsleep)));
            harmony.Patch(Of(nameof(SleepingManager.OnWakeUp)), postfix: Mine(nameof(WakeUp)));
            _patched = true;
            // Without these two a reset by hand is still seen, up to half a second later.
            foreach (var name in new[] { nameof(BaseTrapController.ResetTrap), nameof(BaseTrapController.ResetTrapRemotely) })
                harmony.Patch(AccessTools.Method(typeof(BaseTrapController), name) ?? throw new MissingMethodException(nameof(BaseTrapController), name), Mine(nameof(ByHand)));
        }
        catch (Exception e)
        {
            CoreLog.Fail($"traps: {(_patched ? "resets by hand are noticed later" : "stay as in the game")}: {e}");
        }
    }

    /// <summary>Of this player or a guest.</summary>
    private static void ByHand(BaseTrapController __instance)
    {
        try
        {
            if (!_ownReset && Round.Count > 0)
                Round.Drop(__instance.GetInstanceID());
        }
        catch (Exception e)
        {
            CoreLog.Fail($"traps, a reset by hand: {e}");
        }
    }

    private static void FallAsleep()
    {
        try
        {
            _asleepAt = Repairs.Hours;
        }
        catch (Exception e)
        {
            CoreLog.Fail($"traps, falling asleep: {e}");
        }
    }

    private static void WakeUp()
    {
        try
        {
            if (double.IsNaN(_asleepAt))
                return;
            var now = Repairs.Hours;
            _slept = TrapRound.Slept(_asleepAt, now) ? now - _asleepAt : -1;
            if (_slept < 0)
                CoreLog.Info(FormattableString.Invariant($"traps: the sleep ended after {now - _asleepAt:0.0} h, that is too short"));
            _asleepAt = double.NaN;
        }
        catch (Exception e)
        {
            CoreLog.Fail($"traps, waking up: {e}");
        }
    }

    public void Reset()
    {
        Forget();
        Fresh.Clear();
        _asleepAt = double.NaN;
        _slept = -1;
        _lastNight = "nobody slept yet";
        ForgetCounts();
    }

    private static void Forget()
    {
        Round.Clear();
        Found.Clear();
        Last.Clear();
    }

    public void Update(float now)
    {
        if (_slept >= 0)
        {
            var hours = _slept;
            _slept = -1;
            if (!BoltNetwork.isClient)
            {
                Doing = "looking for traps";
                Begin(hours, now);
            }
        }

        if (Fresh.Count > 0)
            WatchFresh(now);
        if (Found.Count == 0)
            return;
        if (Round.Next(now, out var key))
        {
            Doing = "a trap";
            Look(key, now);
        }

        if (Round.Count == 0 && Found.Count > 0)
            Finish();
    }

    /// <summary>All players sleep at the same time, but not always at the same place.</summary>
    private static void Begin(double hours, float now)
    {
        Forget();
        _sleeps++;
        if (!Settings.Traps.Value)
        {
            _lastNight = "switched off";
            return;
        }

        var players = Players();
        foreach (var trap in All())
        {
            if (trap.IsTriggered && CanBeReset(trap) && IsNear(trap.transform.position, players, Settings.TrapDistance.Value))
                Found[trap.GetInstanceID()] = trap;
        }

        _lastNight = FormattableString.Invariant($"{hours:0.0} h of sleep, {players.Count} player(s), {Found.Count} sprung trap(s) near");
        CoreLog.Info($"traps: {_lastNight}");
        Round.Begin(Found.Keys, now);
    }

    private static void Look(int key, float now)
    {
        var trap = Found[key];
        var sight = See(trap);
        Last[key] = sight;
        // Switched off in the meantime counts at once.
        if (!Settings.Traps.Value)
        {
            Forget();
            return;
        }

        if (!Round.Seen(key, sight, now))
            return;
        _ownReset = true;
        try
        {
            trap.ResetTrap();
        }
        finally
        {
            _ownReset = false;
        }

        if (trap.IsTriggered)
        {
            CoreLog.Fail($"traps: {Kind(trap)} did not let itself be reset");
            return;
        }

        _resets++;
        Last[key] = TrapSight.Set;
        Fresh.Add((trap, now + WatchFor));
    }

    private static void Finish()
    {
        var left = Last.Where(l => l.Value != TrapSight.Set).GroupBy(l => l.Value).Select(g => $"{g.Count()} {g.Key}").ToList();
        _lastNight += $", left alone: {(left.Count == 0 ? "none" : string.Join(", ", left))}";
        CoreLog.Info($"traps: {_lastNight}");
        Forget();
    }

    /// <summary>A trap we have just set must not go off because of that. If it happens anyway, the log says so.</summary>
    private static void WatchFresh(float now)
    {
        for (var i = Fresh.Count - 1; i >= 0; i--)
        {
            var (trap, until) = Fresh[i];
            if (trap != null && trap.IsTriggered)
            {
                _wentOff++;
                CoreLog.Info($"traps: {Kind(trap)} went off again within {WatchFor:0} s after the reset, {(InTheWay(trap) is { } who ? $"{who} is there" : "nobody is there")}");
            }
            else if (trap != null && now < until)
            {
                continue;
            }

            Fresh.RemoveAt(i);
        }
    }

    // ---- what the game knows about a trap ----

    private static IEnumerable<BaseTrapController> All()
    {
        var all = new List<BaseTrapController>();
        foreach (var trap in TrapSaveManager._trapStructures)
        {
            if (trap != null)
                all.Add(trap);
        }

        return all;
    }

    /// <summary>
    /// Only what a player could reset by hand for nothing. The spear thrower needs new spears and gets ready by itself as long as it has some;
    /// leaves and tripwires are used up.
    /// </summary>
    private static bool CanBeReset(BaseTrapController trap) =>
        trap._trapReset != null && trap.TryCast<SpearThrowerTrap>() == null && trap.TryCast<LeafPileTrap>() == null &&
        trap.TryCast<TripwireExplosiveTrap>() == null && trap.TryCast<TripwireMolotovTrap>() == null;

    private static TrapSight See(BaseTrapController trap)
    {
        if (trap == null)
            return TrapSight.Gone;
        if (!trap.IsTriggered)
            return TrapSight.Set;
        var catcher = trap.TryCast<SmallAnimalCatcherTrap>();
        if (catcher != null && catcher.HasCapturedAnimal())
            return TrapSight.HoldsCatch;
        var spin = trap.TryCast<SpinTrap>();
        var grind = trap.TryCast<GrindTrap>();
        if (spin != null && spin._running || grind != null && grind._running)
            return TrapSight.Running;
        return InTheWay(trap) != null ? TrapSight.InTheWay : TrapSight.Ready;
    }

    /// <summary>Who would set it off again at once. The game itself decides which characters and bodies count for a trap.</summary>
    private static string InTheWay(BaseTrapController trap)
    {
        if (trap._onTriggerTrapProxy == null)
            return null;
        var players = Players();
        foreach (var area in trap._onTriggerTrapProxy.GetComponents<Collider>())
        {
            if (area == null || !area.enabled || !area.isTrigger)
                continue;
            var bounds = area.bounds;
            var room = bounds;
            room.Expand(RoomForPlayers * 2f);
            // The position of a player is at the feet or the middle of the body, both count.
            if (players.Any(p => room.Contains(p) || room.Contains(p + Vector3.up)))
                return "a player";
            foreach (var hit in Physics.OverlapBox(bounds.center, bounds.extents, Quaternion.identity, trap._triggerLayers.value, QueryTriggerInteraction.Collide))
            {
                var actor = hit == null ? null : hit.GetComponentInParent<VailActor>();
                if (actor != null && SetsOff(trap, actor))
                    return $"{actor.TypeId}{(actor.IsDead() ? " (dead)" : "")}";
            }
        }

        return null;
    }

    /// <summary>The same questions as in the game's OnTrapTriggered.</summary>
    private static bool SetsOff(BaseTrapController trap, VailActor actor)
    {
        if (trap.IgnoreActor(actor) || trap._ignoreDeadBodies && actor.IsDead() || actor.IsImmuneToPlayerTraps(trap._triggerIgnoreSmallAnimals))
            return false;
        var types = trap._validActorTypes;
        var classes = trap._validActorClasses;
        var everybody = (types == null || types.Count == 0) && (classes == null || classes.Count == 0);
        return everybody || VailTypes.MatchesFilter(actor.TypeId, types, classes);
    }

    private static bool IsNear(Vector3 place, List<Vector3> players, float distance) => players.Any(p => Vector3.Distance(p, place) <= distance);

    private static List<Vector3> Players()
    {
        var places = new List<Vector3>();
        if (LocalPlayer._instance != null)
            places.Add(LocalPlayer.Transform.position);
        if (!BoltNetwork.isRunning)
            return places;
        foreach (var entity in MultiplayerUtilities._playerEntities)
        {
            if (entity != null && entity.isAttached && !entity.isOwner)
                places.Add(entity.transform.position);
        }

        return places;
    }

    private static string Kind(BaseTrapController trap) => trap.GetIl2CppType().Name;

    // ---- tests ----

    private static void ForgetCounts() => (_sleeps, _resets, _wentOff) = (0, 0, 0);

    internal static string Test(string text)
    {
        if (!LocalPlayer.IsInWorld || BoltNetwork.isClient)
            return "FAIL only the host can do this, in a world";
        if (!_patched)
            return "FAIL sleeping is not noticed, see core.log";
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var number = words.Length > 1 && int.TryParse(words[1], out var n) ? n : 0;
        var state = $"sleeps {_sleeps}, resets {_resets}, went off again {_wentOff}, still waiting {Round.Count}, last night: {_lastNight}; {(Settings.Traps.Value ? $"on, {Settings.TrapDistance.Value} m" : "off")}";
        switch (words.FirstOrDefault())
        {
            case "status":
                return $"INFO {state}";
            case "list":
                var players = Players();
                return $"INFO {string.Join(", ", All().Select(t => FormattableString.Invariant($"{Kind(t)} {players.Min(p => Vector3.Distance(p, t.transform.position)):0} m {(CanBeReset(t) ? See(t) : t.IsTriggered ? "sprung, never reset" : "set, never reset")} {InTheWay(t)}").TrimEnd()))}";
            case "on":
            case "off":
                Settings.Traps.Value = words[0] == "on";
                return $"PASS traps {words[0]}";
            case "distance":
                Settings.TrapDistance.Value = number;
                return $"{(Settings.TrapDistance.Value == number ? "PASS" : "FAIL")} {Settings.TrapDistance.Value} m";
            case "count":
                ForgetCounts();
                return "PASS counting from now on";
            case "slept":
                return $"{(_sleeps == Math.Max(number, 1) ? "PASS" : "FAIL")} {state}";
            case "resets":
                return $"{(_resets == number && Round.Count == 0 ? "PASS" : "FAIL")} {state}";
            case "done":
                return $"{(_sleeps > 0 && _resets > 0 && Round.Count == 0 && _slept < 0 ? "PASS" : "FAIL")} {state}";
            case "waits":
                return $"{(Round.Count == Math.Max(number, 1) ? "PASS" : "FAIL")} {state}";
            case "quiet":
                return $"{(_wentOff == 0 && Fresh.Count == 0 ? "PASS" : "FAIL")} {state}";
            default:
                return "FAIL core traps status, list, on, off, distance 100, count, slept 1, resets 3, done, waits 1, quiet";
        }
    }
}
