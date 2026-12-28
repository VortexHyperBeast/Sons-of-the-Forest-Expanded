using HarmonyLib;
using Sons.Weapon;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ExpandedCore;

/// <summary>
/// A wider, brighter flashlight that reaches further: the hand one, the one on a gun, and those of the other players as this PC draws them.
/// Only the picture changes, with this PC's own settings. Battery, shadows and what enemies notice stay as in the game
/// (the game sets the light's intensity, we only set its cone, range and dimmer). The numbers are in <see cref="FlashlightRules"/>.
/// </summary>
internal sealed class Flashlight : IFeature
{
    private const float LookEvery = 0.1f;
    private const float LookAhead = 8f;
    private const float EaseSpeed = 6f;

    public static readonly Type[] GameTypes = { typeof(FlashlightController), typeof(WeaponMods), typeof(HDAdditionalLightData), typeof(Light), typeof(Camera) };

    private sealed class Lamp
    {
        public HDAdditionalLightData Data;
        public Light Light;
        public float Angle;
        public float Inner;
        public float Range;
        public float Dimmer;
        public bool Changed;
        public float Distance = LookAhead;
    }

    private static readonly Dictionary<int, Lamp> Lamps = new();
    private static readonly List<int> Gone = new();
    private static float _nextLook;
    private static float _seen = LookAhead;

    // For tests.
    private static readonly List<float> Frames = new();
    private static bool _measuring;

    public string Name => "flashlight";

    public string Doing { get; private set; } = "";

    public static void Patch(HarmonyLib.Harmony harmony)
    {
        var hand = new HarmonyMethod(typeof(Flashlight), nameof(SeenHand));
        foreach (var method in new[] { nameof(FlashlightController.Initialize), nameof(FlashlightController.Update), nameof(FlashlightController.NetworkActivation) })
            harmony.Patch(AccessTools.Method(typeof(FlashlightController), method), postfix: hand);
        harmony.Patch(AccessTools.Method(typeof(WeaponMods), nameof(WeaponMods.ApplyMod)), postfix: new HarmonyMethod(typeof(Flashlight), nameof(SeenGunMod)));
    }

    private static void SeenHand(FlashlightController __instance) => Add(__instance._light);

    private static void SeenGunMod(WeaponMods __instance, Sons.Items.Core.WeaponMod __0)
    {
        var mod = __instance.GetAttachedModObject(__0);
        if (mod == null)
            return;
        foreach (var data in mod.GetComponentsInChildren<HDAdditionalLightData>(true))
            Add(data);
    }

    private static void Add(HDAdditionalLightData data)
    {
        if (data == null || Lamps.ContainsKey(data.GetInstanceID()))
            return;
        var light = data.GetComponent<Light>();
        if (light == null || light.type != LightType.Spot)
            return;
        Lamps[data.GetInstanceID()] = new Lamp
        {
            Data = data, Light = light,
            Angle = light.spotAngle, Inner = data.innerSpotPercent, Range = light.range, Dimmer = data.lightDimmer,
        };
    }

    public void Update(float now)
    {
        if (_measuring)
            Frames.Add(Time.unscaledDeltaTime * 1000f);
        if (!Session.Ready || Lamps.Count == 0)
            return;
        var on = Settings.Flashlight.Value;
        if (on && Settings.FlashlightSoftNear.Value && now >= _nextLook)
        {
            _nextLook = now + LookEvery;
            _seen = Ahead();
        }

        foreach (var pair in Lamps)
        {
            var lamp = pair.Value;
            if (lamp.Data == null)
            {
                Gone.Add(pair.Key);
                continue;
            }

            if (!on)
                Restore(lamp);
            else if (lamp.Data.gameObject.activeInHierarchy && lamp.Light.enabled)
                Apply(lamp);
        }

        foreach (var id in Gone)
            Lamps.Remove(id);
        Gone.Clear();
    }

    public void Reset()
    {
        Lamps.Clear();
        Frames.Clear();
        _measuring = false;
        _seen = LookAhead;
        Doing = "";
    }

    private void Apply(Lamp lamp)
    {
        var angle = FlashlightRules.Angle(lamp.Angle, Settings.FlashlightWidth.Value);
        var range = FlashlightRules.Range(lamp.Range, Settings.FlashlightReach.Value);
        if (!lamp.Changed || Math.Abs(lamp.Light.spotAngle - angle) > 0.01f || Math.Abs(lamp.Light.range - range) > 0.01f)
        {
            Doing = "cone and range";
            lamp.Data.SetSpotAngle(angle, FlashlightRules.InnerPercent(lamp.Inner));
            lamp.Data.SetRange(range);
            lamp.Changed = true;
        }

        // Only what this player holds looks dazzling to them up close.
        var near = Settings.FlashlightSoftNear.Value && Own(lamp) ? _seen : LookAhead;
        lamp.Distance = Mathf.Lerp(lamp.Distance, near, Mathf.Clamp01(Time.deltaTime * EaseSpeed));
        var dimmer = lamp.Dimmer * FlashlightRules.Boost(Settings.FlashlightBrightness.Value, lamp.Distance);
        if (lamp.Data.lightUnit == LightUnit.Lumen && lamp.Data.enableSpotReflector)
            dimmer *= FlashlightRules.ConeFix(lamp.Angle, angle);
        if (Math.Abs(lamp.Data.lightDimmer - dimmer) > 0.01f)
            lamp.Data.lightDimmer = dimmer;
    }

    private static void Restore(Lamp lamp)
    {
        if (!lamp.Changed)
            return;
        lamp.Data.SetSpotAngle(lamp.Angle, lamp.Inner);
        lamp.Data.SetRange(lamp.Range);
        lamp.Data.lightDimmer = lamp.Dimmer;
        lamp.Changed = false;
    }

    private static bool Own(Lamp lamp) => LocalPlayer._instance != null && lamp.Data.transform.IsChildOf(LocalPlayer.Transform);

    private static float Ahead()
    {
        var camera = Camera.main;
        if (camera == null)
            return LookAhead;
        var eye = camera.transform;
        // Starts a little ahead, past the player's own body and what is in their hands.
        return Physics.Raycast(eye.position + eye.forward * 0.6f, eye.forward, out var hit, LookAhead, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            ? hit.distance + 0.6f
            : LookAhead;
    }

    /// <summary>For tests: core flashlight status, old, new, others, measure, frames.</summary>
    public static string Test(string what)
    {
        var lit = Lamps.Values.Where(l => l.Data != null && l.Data.gameObject.activeInHierarchy && l.Light.enabled).ToList();
        switch (what)
        {
            case "old" or "new":
                Settings.Flashlight.Value = what == "new";
                return $"PASS the {what} light is on. PICTURE: {what} light now";
            case "status":
                return Describe(lit.Where(Own).ToList(), "own");
            case "others":
                return Describe(lit.Where(l => !Own(l)).ToList(), "other players'");
            case "measure":
                Frames.Clear();
                _measuring = true;
                return "PASS measuring frame times";
            case "frames":
                _measuring = false;
                return FrameTimes();
            default:
                return "FAIL core flashlight status, old, new, others, measure or frames";
        }
    }

    private static string Describe(List<Lamp> lamps, string whose)
    {
        if (lamps.Count == 0)
            return $"FAIL no {whose} flashlight is on ({Lamps.Count} seen)";
        var want = Settings.Flashlight.Value;
        var right = lamps.All(l => !want || l.Changed && Math.Abs(l.Light.spotAngle - FlashlightRules.Angle(l.Angle, Settings.FlashlightWidth.Value)) < 0.5f);
        var text = string.Join("; ", lamps.Select(l => FormattableString.Invariant(
            $"cone {l.Angle:0.#} -> {l.Light.spotAngle:0.#}, inner {l.Inner:0} -> {l.Data.innerSpotPercent:0} %, range {l.Range:0.#} -> {l.Light.range:0.#} m, dimmer {l.Dimmer:0.##} -> {l.Data.lightDimmer:0.##}, intensity {l.Data.intensity:0.#} {l.Data.lightUnit}, shadows {l.Light.shadows}")));
        return $"{(right ? "PASS" : "FAIL")} {whose} flashlight, mod {(want ? "on" : "off")}: {text}";
    }

    private static string FrameTimes()
    {
        if (Frames.Count < 30)
            return $"FAIL only {Frames.Count} frames measured";
        var sorted = Frames.OrderBy(f => f).ToList();
        return FormattableString.Invariant(
            $"PASS frames: average {sorted.Average():0.0} ms, 95 % under {sorted[sorted.Count * 95 / 100]:0.0} ms, {sorted.Count} frames, vsync {QualitySettings.vSyncCount}, cap {Application.targetFrameRate}");
    }
}
