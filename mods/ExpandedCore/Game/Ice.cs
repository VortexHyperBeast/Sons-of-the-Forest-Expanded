using System.Globalization;
using Construction;
using Endnight.Extensions;
using HarmonyLib;
using Sons.Atmosphere;
using Sons.Crafting.Structures;
using Sons.Gameplay;
using TheForest.Utils;
using TheForest.World;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// In winter a burning fire melts the ice of a water collector next to it. The game itself keeps the ice in the save and
/// shows it to the guests, so only the host has to switch it. The times are in <see cref="IceRules"/>.
/// </summary>
internal sealed class Ice : IFeature
{
    private const string SavedName = "ice";
    private const float Every = 2f;
    /// <summary>After loading, the game needs a moment until it knows the season.</summary>
    private const float Settle = 10f;

    private static readonly Dictionary<IntPtr, RainCatcher> Collectors = new();
    private static readonly Dictionary<IntPtr, CookingFireNew> Fires = new();

    private Dictionary<string, IceRules.Ice> _ice = new();
    private WorldData _readFrom;
    private float _next, _since = -1f;

    public string Name => "ice";
    public float Rest => 0.1f;
    public string Doing { get; private set; } = "";

    public static void Patch(HarmonyLib.Harmony harmony)
    {
        Hook(harmony, typeof(RainCatcher), "OnEnable", nameof(CollectorOn));
        Hook(harmony, typeof(RainCatcher), "OnDisable", nameof(CollectorOff));
        Hook(harmony, typeof(CookingFireNew), "OnEnable", nameof(FireOn));
        Hook(harmony, typeof(CookingFireNew), "OnDisable", nameof(FireOff));
    }

    private static void Hook(HarmonyLib.Harmony harmony, Type type, string method, string ours) =>
        harmony.Patch(AccessTools.Method(type, method), postfix: new HarmonyMethod(typeof(Ice), ours));

    private static void CollectorOn(RainCatcher __instance) => Collectors[__instance.Pointer] = __instance;
    private static void CollectorOff(RainCatcher __instance) => Collectors.Remove(__instance.Pointer);
    private static void FireOn(CookingFireNew __instance) => Fires[__instance.Pointer] = __instance;
    private static void FireOff(CookingFireNew __instance) => Fires.Remove(__instance.Pointer);

    private static bool Winter => SeasonsManager.Instance != null && SeasonsManager.ActiveSeason == SeasonsManager.Season.Winter;
    private static bool Snowing => WeatherSystem.Instance is { } weather && weather.IsSnowing;

    public void Update(float now)
    {
        if (now < _next)
            return;
        var passed = Every;
        _next = now + Every;
        // Time.timeScale is 0 in a paused game alone: then nothing melts.
        if (BoltNetwork.isClient || !Settings.MeltCollectors.Value || !Session.Ready || !LocalPlayer.IsInWorld || Time.timeScale == 0f)
            return;
        if (_since < 0f)
            _since = now;
        if (now - _since < Settle)
            return;
        if (_readFrom != Worlds.Data)
        {
            _readFrom = Worlds.Data;
            _ice = IceRules.Read(Worlds.Data.Parts.TryGetValue(SavedName, out var saved) ? saved : null);
        }

        if (Collectors.Count == 0)
            return;
        Doing = "look at the water collectors";
        bool winter = Winter, snowing = winter && Snowing, changed = false;
        foreach (var catcher in Collectors.Values)
        {
            if (catcher == null)
                continue;
            var key = KeyOf(catcher);
            if (!_ice.TryGetValue(key, out var ice))
            {
                if (!winter || !catcher._isFrozen)
                    continue;
                _ice[key] = ice = new IceRules.Ice();
            }

            var melted = ice.Melted;
            var burning = winter && FireNear(catcher.transform.position) != null;
            var change = IceRules.Step(ice, passed, winter, burning, catcher._isFrozen);
            if (change != IceRules.Change.None)
            {
                catcher.SetFrozen(change == IceRules.Change.Freeze);
                CoreLog.Info($"ice: the collector at {key} {(change == IceRules.Change.Freeze ? "froze again" : "thawed")}");
            }

            changed |= melted != ice.Melted;
            if (snowing && ice.Melted && !catcher._isFrozen)
                Collect(catcher, ice, passed);
            else
                ice.Volume = -1f;
        }

        if (changed)
            Worlds.Data.Parts[SavedName] = IceRules.Write(_ice);
    }

    public void Reset()
    {
        _ice = new Dictionary<string, IceRules.Ice>();
        _readFrom = null;
        _next = 0f;
        _since = -1f;
    }

    private static void Collect(RainCatcher catcher, IceRules.Ice ice, float seconds)
    {
        var volume = IceRules.Snow(catcher._currentVolume, ice.Volume, catcher._maxVolume, seconds);
        ice.Volume = volume;
        if (volume == catcher._currentVolume)
            return;
        catcher._currentVolume = volume;
        catcher.UpdateCollectedRainVisuals();
        if (catcher.entity != null && catcher.entity.IsAttachedSafe())
            catcher.state.CurrentVolume = volume;
    }

    private static string KeyOf(RainCatcher catcher)
    {
        var at = catcher.transform.position;
        return IceRules.Key(at.x, at.y, at.z);
    }

    private static CookingFireNew FireNear(Vector3 at)
    {
        foreach (var fire in Fires.Values)
        {
            if (fire != null && fire.IsLit && (fire.transform.position - at).sqrMagnitude <= IceRules.FireRange * IceRules.FireRange)
                return fire;
        }

        return null;
    }

    // What follows is only for the test console ("core ice ..."). Season: "game season winter".

    public static string Test(string what)
    {
        if (!LocalPlayer.IsInWorld)
            return "FAIL ice: not in the world";
        var here = LocalPlayer.Transform.position;
        var catcher = Collectors.Values.Where(c => c != null).OrderBy(c => (c.transform.position - here).sqrMagnitude).FirstOrDefault();
        var fire = Fires.Values.Where(f => f != null).OrderBy(f => (f.transform.position - (catcher == null ? here : catcher.transform.position)).sqrMagnitude).FirstOrDefault();
        switch (what)
        {
            case "status":
                return $"INFO ice: {(Winter ? "winter" : "not winter")}, {(Snowing ? "snowing" : "not snowing")}, {Collectors.Count} collector(s), {Fires.Count} fire(s). " +
                       (catcher == null ? "No collector." : FormattableString.Invariant($"Nearest: {(catcher._isFrozen ? "frozen" : "thawed")}, water {catcher._currentVolume:0.00} of {catcher._maxVolume:0.00}, {(catcher.transform.position - here).magnitude:0} m away, ")) +
                       (fire == null ? "no fire" : FormattableString.Invariant($"next fire {(fire.IsLit ? "burns" : "is out")} {(fire.transform.position - (catcher == null ? here : catcher.transform.position)).magnitude:0.0} m from it"));
            case "frozen":
            case "thawed":
                if (catcher == null)
                    return "FAIL ice: no collector";
                return $"{(catcher._isFrozen == (what == "frozen") ? "PASS" : "FAIL")} ice: the nearest collector is {(catcher._isFrozen ? "frozen" : "thawed")}";
            case "water":
                return catcher == null ? "FAIL ice: no collector" : FormattableString.Invariant($"{(catcher._currentVolume > 0f ? "PASS" : "FAIL")} ice: water {catcher._currentVolume:0.00}");
            case "place":
                return Place(here + LocalPlayer.Transform.forward * 3f, c => c.GetComponentInChildren<RainCatcher>(true) != null, "a water collector");
            case "fire":
                return PlaceFire(catcher == null ? here + LocalPlayer.Transform.forward * 3f : catcher.transform.position + LocalPlayer.Transform.right * 2f);
            case "light":
            case "out":
                if (catcher != null)
                    fire = Fires.Values.Where(f => f != null && (f.transform.position - catcher.transform.position).magnitude <= IceRules.FireRange)
                        .OrderBy(f => (f.transform.position - catcher.transform.position).sqrMagnitude).FirstOrDefault();
                // A campfire burns out by itself after a minute or two: then it is already out.
                if (fire == null)
                    return what == "out" ? "PASS ice: no fire burns by the collector" : "FAIL ice: no fire by the collector";
                if (what == "light")
                    fire.SetAlight();
                else
                    fire.SetPutOut();
                return $"{(fire.IsLit == (what == "light") ? "PASS" : "FAIL")} ice: the fire {(fire.IsLit ? "burns" : "is out")}";
            default:
                return "FAIL core ice status, ice place, ice fire, ice light, ice out, ice frozen, ice thawed, ice water";
        }
    }

    private static Vector3 OnGround(Vector3 at) =>
        Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 20f) ? hit.point : at;

    private static string Place(Vector3 at, Func<GameObject, bool> wanted, string what)
    {
        var system = UnityEngine.Object.FindObjectOfType<StructureCraftingSystem>();
        if (system == null)
            return "FAIL ice: no building system";
        var recipes = system._recipeDatabase._recipes;
        for (var i = 0; i < recipes.Count; i++)
        {
            var recipe = recipes[i];
            if (recipe == null || recipe.CompletedStructurePrefab == null || !wanted(recipe.CompletedStructurePrefab))
                continue;
            system.PlaceStructureNode(recipe, OnGround(at), Quaternion.identity, false, default, true, false, null);
            return $"PASS ice: built {what} ({recipe.Name})";
        }

        return $"FAIL ice: the game has no building plan for {what}";
    }

    /// <summary>A campfire is no building plan. Kelvin's way of building one makes a real one, which the guests see too.</summary>
    private static string PlaceFire(Vector3 at)
    {
        if (BoltNetwork.isClient)
            return "FAIL ice: only the host can do this";
        var builder = UnityEngine.Object.FindObjectOfType<ConstructionVailActions>();
        if (builder == null)
            return "FAIL ice: no builder for a campfire, light one by hand next to the collector";
        builder.Sons_Ai_Vail_IConstructionVailActions_BuildFire(OnGround(at), Quaternion.identity);
        // It takes a moment to stand: "ice light" says when it does.
        return "PASS ice: asked the game to build a campfire";
    }
}
