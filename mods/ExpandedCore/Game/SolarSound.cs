using System.Reflection;
using System.Text;
using Construction;
using FMOD.Studio;
using HarmonyLib;
using Sons.Electricity;
using Sons.Items.Core;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Makes solar panels quieter for this player, and nothing else. No work per frame: the volume is set when the game
/// starts a panel's sound, and set again on the known ones when the setting changes.
/// </summary>
internal sealed class SolarSound : IFeature
{
    private static readonly VolumeBook Book = new();
    private static readonly SafeMode Safe = new();
    private static readonly Dictionary<IntPtr, SolarPanel> Panels = new();
    private static readonly Dictionary<IntPtr, FMOD_StudioEventEmitter> Emitters = new();
    private static readonly Dictionary<IntPtr, SonsFMODEventEmitter> OtherEmitters = new();
    private static bool _patched;
    private static SolarHum _hum = SolarVolume.Default;

    public string Name => "solar panel sound";
    public float Rest => 0.1f;

    public void Update(float now)
    {
        var hum = SolarVolume.Parse(Settings.SolarSound.Value);
        if (hum == _hum)
            return;
        _hum = hum;
        ApplyAll();
    }

    public void Reset()
    {
        Safe.Reset();
        Panels.Clear();
        Emitters.Clear();
        OtherEmitters.Clear();
        Book.Clear();
    }

    public static void Patch(HarmonyLib.Harmony harmony)
    {
        _hum = SolarVolume.Parse(Settings.SolarSound.Value);
        HarmonyMethod Mine(string name) => new(typeof(SolarSound).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static));
        void After(Type type, string method, string mine)
        {
            try
            {
                var target = AccessTools.Method(type, method) ?? throw new MissingMethodException(type.Name, method);
                harmony.Patch(target, postfix: Mine(mine));
                _patched = true;
            }
            catch (Exception e)
            {
                CoreLog.Fail($"solar panel sound: {type.Name}.{method} stays as in the game: {e}");
            }
        }

        // The panel's own loop, and the sound emitters that the panel's model may carry.
        After(typeof(SolarPanel), nameof(SolarPanel.UpdateSfx), nameof(AfterPanelSound));
        After(typeof(FMOD_StudioEventEmitter), nameof(FMOD_StudioEventEmitter.StartEvent), nameof(AfterEmitter));
        After(typeof(SonsFMODEventEmitter), nameof(SonsFMODEventEmitter.Play), nameof(AfterOtherEmitter));
    }

    private static void AfterPanelSound(SolarPanel __instance) => Guarded(() =>
    {
        Panels[__instance.Pointer] = __instance;
        Apply(__instance._batterySfxEventInstance);
    });

    private static void AfterEmitter(FMOD_StudioEventEmitter __instance) => Guarded(() =>
    {
        if (!OnPanel(__instance))
            return;
        Emitters[__instance.Pointer] = __instance;
        Apply(__instance.evt);
    });

    private static void AfterOtherEmitter(SonsFMODEventEmitter __instance) => Guarded(() =>
    {
        if (!OnPanel(__instance))
            return;
        OtherEmitters[__instance.Pointer] = __instance;
        Apply(__instance.instance);
    });

    private static bool OnPanel(Component sound) =>
        sound.GetComponentInParent<SolarPanelStructure>() != null || sound.GetComponentInParent<SolarPanel>() != null;

    private static void Guarded(Action work)
    {
        if (Safe.Off)
            return;
        try
        {
            work();
        }
        catch (Exception e)
        {
            CoreLog.Fail($"solar panel sound: {e}");
            Safe.Error(Time.realtimeSinceStartup);
        }
    }

    private static void Apply(EventInstance sound)
    {
        if (!sound.isValid())
            return;
        sound.getVolume(out var current);
        sound.setVolume(Book.Apply(sound.handle, current, SolarVolume.Factor(_hum)));
    }

    private static void ApplyAll() => Guarded(() =>
    {
        foreach (var panel in Alive(Panels))
            Apply(panel._batterySfxEventInstance);
        foreach (var emitter in Alive(Emitters))
            Apply(emitter.evt);
        foreach (var emitter in Alive(OtherEmitters))
            Apply(emitter.instance);
    });

    /// <summary>Forgets those the game has removed.</summary>
    private static List<T> Alive<T>(Dictionary<IntPtr, T> known) where T : UnityEngine.Object
    {
        foreach (var key in known.Where(p => p.Value == null).Select(p => p.Key).ToList())
            known.Remove(key);
        return known.Values.ToList();
    }

    // ----- Test console: "core solar ..." -----

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (words.FirstOrDefault())
        {
            case "place":
                return Place();
            case "battery":
                return Battery();
            case "report":
                return Report();
            case "set" when words.Length > 1 && Enum.TryParse<SolarHum>(words[1], true, out var hum):
                Settings.SolarSound.Value = hum.ToString();
                _hum = hum;
                ApplyAll();
                return $"PASS solar panel sound: {hum}";
            default:
                return "FAIL core solar place, battery, report, set asingame, set quieter30, set silent";
        }
    }

    /// <param name="side">Metres to the right of the place in front of the player.</param>
    internal static string Place(float side = 0f)
    {
        if (BoltNetwork.isClient || !LocalPlayer.IsInWorld)
            return "FAIL only the host in a world can place a panel";
        var item = ItemDatabaseManager.Items.ToArray().FirstOrDefault(i => i != null && string.Equals(i.Name, "SolarPanel", StringComparison.OrdinalIgnoreCase));
        if (item == null)
            return "FAIL no item SolarPanel";
        ModuleProfile profile = null;
        foreach (var found in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<ModuleProfileDatabase>()))
        {
            if (found.Cast<ModuleProfileDatabase>().TryGetMatchingProfile(item, out profile) && profile != null)
                break;
        }

        var manager = UnityEngine.Object.FindObjectOfType<ConstructionManager>();
        if (profile == null || manager == null)
            return $"FAIL building profile {profile != null}, construction manager {manager != null}";
        var player = LocalPlayer.Transform;
        var at = player.position + player.forward * 3f + player.right * side;
        // The ground: the first thing under a point above the spot that is not a character.
        if (Physics.Raycast(at + Vector3.up * 10f, Vector3.down, out var hit, 40f, LayerMask.GetMask("Terrain"), QueryTriggerInteraction.Ignore))
            at = hit.point;
        var structure = StructureCreationUtils.GetNewSolarPanel(at, Quaternion.identity);
        manager.AddElementToStructure(structure, at, Quaternion.identity, profile.Cast<IPlaceElementProfile>());
        var panel = structure.GetComponentInChildren<SolarPanel>();
        return panel != null
            ? FormattableString.Invariant($"PASS a panel at {at.x:0.0} {at.y:0.0} {at.z:0.0}")
            : "FAIL the structure was made but has no panel in it yet";
    }

    private static IEnumerable<SolarPanelStructure> AllPanels() =>
        UnityEngine.Object.FindObjectsOfType<SolarPanelStructure>().ToArray()
            .OrderBy(p => Vector3.Distance(p.transform.position, LocalPlayer.Transform.position));

    /// <summary>Gives the nearest panel the battery upgrade, whose loop is one of the panel's sounds.</summary>
    private static string Battery()
    {
        if (!LocalPlayer.IsInWorld)
            return "FAIL not in a world";
        var panel = AllPanels().FirstOrDefault()?.GetComponentInChildren<SolarPanel>();
        if (panel == null)
            return "FAIL no panel";
        panel.HasBatteryUpgrade = true;
        panel.UpdateSfx();
        return $"PASS battery upgrade set, its sound is \"{panel._batterySfx}\"";
    }

    /// <summary>Every sound on every panel with the game's volume and the one it has now.</summary>
    private static string Report()
    {
        if (!LocalPlayer.IsInWorld)
            return "FAIL not in a world";
        var factor = SolarVolume.Factor(_hum);
        var text = new StringBuilder();
        int panels = 0, playing = 0, wrong = 0;

        void Line(string kind, string path, EventInstance sound)
        {
            if (!sound.isValid())
            {
                text.AppendLine($"  {kind} \"{path}\": not playing");
                return;
            }

            sound.getVolume(out var now);
            sound.getPlaybackState(out var state);
            var game = Book.Game(sound.handle);
            playing++;
            if (game < 0f || Math.Abs(now - game * factor) > 0.001f)
                wrong++;
            var before = game < 0f ? "never touched" : FormattableString.Invariant($"{game:0.####}");
            text.AppendLine(FormattableString.Invariant($"  {kind} \"{path}\": {state}, volume before {before}, after {now:0.####}"));
        }

        foreach (var structure in AllPanels())
        {
            panels++;
            text.AppendLine(FormattableString.Invariant($"panel {panels}, {Vector3.Distance(structure.transform.position, LocalPlayer.Transform.position):0} m away"));
            foreach (var panel in structure.GetComponentsInChildren<SolarPanel>(true))
                Line("panel loop", panel._batterySfx, panel._batterySfxEventInstance);
            foreach (var emitter in structure.GetComponentsInChildren<FMOD_StudioEventEmitter>(true))
                Line("emitter", emitter.GetEventPath(), emitter.evt);
            foreach (var emitter in structure.GetComponentsInChildren<SonsFMODEventEmitter>(true))
                Line("emitter", emitter.GetEventPath(), emitter.instance);
        }

        var verdict = playing > 0 && wrong == 0 ? "PASS" : "FAIL";
        var head = FormattableString.Invariant($"{verdict} setting {_hum} (x{factor:0.####}), {panels} panels, {playing} sounds, {wrong} at a wrong volume, patched {_patched}, off {Safe.Off}");
        return $"{head}\n{text}".TrimEnd();
    }
}
