using Construction;
using HarmonyLib;
using Sons.Crafting.Structures;
using Sons.Environment;
using TheForest.Utils;
using TheForest.World;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Torches that players put up burn for ever, also in the rain. A wall torch does so in the game already.
/// A standing torch is a small campfire with fuel: when one is lit, its fuel stops going down and the rain leaves it alone.
/// Real campfires stay as they are. It works only at the moment a torch is lit, loaded or placed, never per frame.
/// </summary>
internal sealed class PlacedTorches : IFeature
{
    private const string StandingName = "StandingFire";
    private const string WallName = "WallTorchStructure";
    private const int MostParents = 8;
    private const float Near = 40f;

    public static readonly Type[] GameTypes = { typeof(CookingFireNew), typeof(CookingFireNew.FuelController), typeof(WeatherSystem), typeof(ScrewStructure) };

    private sealed class Known
    {
        public CookingFireNew Fire;
        public float Drain;
        public float DrainInRain;
    }

    private static readonly List<CookingFireNew> Seen = new();
    private static readonly Dictionary<int, Known> Torches = new();
    private static readonly Dictionary<int, float> Fuel = new();
    private static bool _on;

    public string Name => "placed torches";
    public float Rest => 0.1f;

    public string Doing => "";

    public static void Patch(HarmonyLib.Harmony harmony)
    {
        var seen = new HarmonyMethod(typeof(PlacedTorches), nameof(See));
        harmony.Patch(AccessTools.Method(typeof(CookingFireNew), nameof(CookingFireNew.On)), postfix: seen);
        harmony.Patch(AccessTools.Method(typeof(CookingFireNew), nameof(CookingFireNew.OnEnable)), postfix: seen);
    }

    /// <summary>Only noted here: while the world loads the fire is not finished yet.</summary>
    private static void See(CookingFireNew __instance) => Seen.Add(__instance);

    public void Update(float now)
    {
        if (!Session.Ready)
            return;
        var on = Settings.PlacedTorchesOn;
        if (on != _on)
        {
            _on = on;
            foreach (var torch in Torches.Values.Where(t => t.Fire != null))
                Set(torch, on);
        }

        if (Seen.Count == 0 || !PlayerView.MayPrepare)
            return;
        foreach (var fire in Seen)
        {
            if (fire == null || !fire.IsLit || !IsStanding(fire))
                continue;
            var id = fire.GetInstanceID();
            if (!Torches.TryGetValue(id, out var torch))
            {
                Torches[id] = torch = new Known { Fire = fire, Drain = fire._fuel._drainRate, DrainInRain = fire._fuel._drainRateRaining };
                CoreLog.Info(FormattableString.Invariant($"placed torches: one burns at {fire.transform.position.x:0} {fire.transform.position.z:0}, fuel {fire._fuel.Amount:0} of {fire._fuel.MaxAmount:0}, went down by {torch.Drain}, in rain {torch.DrainInRain}"));
            }

            if (on)
                Set(torch, true);
        }

        Seen.Clear();
    }

    public void Reset()
    {
        Seen.Clear();
        Torches.Clear();
        Fuel.Clear();
        _on = false;
    }

    private static void Set(Known torch, bool forEver)
    {
        var fire = torch.Fire;
        fire._fuel._drainRate = forEver ? 0f : torch.Drain;
        fire._fuel._drainRateRaining = forEver ? 0f : torch.DrainInRain;
        var wettable = fire.Cast<IEnvironmentWetnessReceiver>();
        WeatherSystem.Unregister(wettable);
        if (!forEver)
        {
            if (WeatherSystem.Instance != null)
                WeatherSystem.Instance.Register(wettable);
            return;
        }

        fire._currentWetness = 0f;
        if (BoltNetwork.isClient || fire._fuel.Amount >= fire._fuel.MaxAmount)
            return;
        fire._saveData.Fuel = fire._fuel.MaxAmount;
        fire.FuelChanged(); // Tells the guests.
    }

    private static bool IsStanding(CookingFireNew fire)
    {
        var part = fire.transform;
        for (var i = 0; i < MostParents && part != null; i++, part = part.parent)
        {
            if (part.name.StartsWith(StandingName))
                return true;
        }

        return false;
    }

    // ---- tests ----

    private static List<CookingFireNew> Standing()
    {
        var me = LocalPlayer.Transform.position;
        return UnityEngine.Object.FindObjectsOfType<CookingFireNew>().Where(f => Vector3.Distance(f.transform.position, me) < Near && IsStanding(f))
            .OrderBy(f => Vector3.Distance(f.transform.position, me)).ToList();
    }

    private static List<GameObject> Walls()
    {
        var me = LocalPlayer.Transform.position;
        return UnityEngine.Object.FindObjectsOfType<ScrewStructure>().Where(e => e.name.StartsWith(WallName) && !e.name.Contains("Node") && Vector3.Distance(e.transform.position, me) < Near)
            .Select(e => e.gameObject).ToList();
    }

    public static string Test(string what)
    {
        if (!LocalPlayer.IsInWorld)
            return "FAIL the player is not in a world";
        var fires = Standing();
        var lit = fires.Where(f => f.IsLit).ToList();
        var text = FormattableString.Invariant($"{fires.Count} standing torch(es) near, {lit.Count} lit: {string.Join("; ", fires.Select(f => FormattableString.Invariant($"fuel {f._fuel.Amount:0.00} of {f._fuel.MaxAmount:0}, goes down by {f._fuel._drainRate}, in rain {f._fuel._drainRateRaining}, wet {f._currentWetness:0.00}")))}");
        switch (what)
        {
            case "status":
                return $"INFO {text}";
            case "light":
                if (BoltNetwork.isClient)
                    return "FAIL only the host can do this";
                foreach (var fire in fires.Where(f => !f.IsLit))
                    fire.SetAlight();
                return fires.Count > 0 ? $"PASS lit all of them; {text}" : $"FAIL {text}";
            case "lit":
                return fires.Count > 0 && lit.Count == fires.Count ? $"PASS {text}" : $"FAIL {text}";
            case "forever":
                return lit.Count > 0 && lit.All(f => f._fuel._drainRate == 0f && f._fuel._drainRateRaining == 0f) ? $"PASS {text}" : $"FAIL {text}";
            case "remember":
                Fuel.Clear();
                foreach (var fire in lit)
                    Fuel[fire.GetInstanceID()] = fire._fuel.Amount;
                return lit.Count > 0 ? $"PASS {text}" : $"FAIL {text}";
            case "kept" or "fell":
                var changes = lit.Where(f => Fuel.ContainsKey(f.GetInstanceID())).Select(f => f._fuel.Amount - Fuel[f.GetInstanceID()]).ToList();
                var good = changes.Count > 0 && changes.Count == Fuel.Count && (what == "kept" ? changes.All(c => c > -0.01f) : changes.All(c => c < -0.05f));
                return $"{(good ? "PASS" : "FAIL")} {changes.Count} of {Fuel.Count} remembered still burn, fuel changed by {string.Join(", ", changes.Select(c => c.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)))}; {text}";
            case "walls":
                var walls = Walls();
                var bright = walls.Count(w => w.GetComponentsInChildren<Light>().Any(l => l.isActiveAndEnabled));
                return $"{(walls.Count > 0 && bright == walls.Count ? "PASS" : "FAIL")} {walls.Count} wall torch(es) near, {bright} shine";
            case "on" or "off":
                if (BoltNetwork.isClient)
                    return "FAIL the host's setting counts";
                Settings.PlacedTorches.Value = what == "on";
                return $"PASS placed torches burn for ever: {what}";
            default:
                return "FAIL core torch placed status, light, lit, forever, remember, kept, fell, walls, on, off";
        }
    }
}
