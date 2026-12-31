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
/// updates a panel's sound, and set again on the known ones when the setting changes.
///
/// A panel has two hums (read in the game's code and files), both started by SolarPanel.UpdateSfx on every PC, which
/// the panel's Refresh calls: ElectricGrid_batteryHum while it is wired to a grid and at work (the code every power
/// source has, built into the panel's method), and electricFence_hum with the battery upgrade. The model has no sound
/// emitter. The low-power warning pulse stays as in the game.
/// </summary>
internal sealed class SolarSound : IFeature
{
    private static readonly VolumeBook Book = new();
    private static readonly SafeMode Safe = new();
    private static readonly Dictionary<IntPtr, SolarPanel> Panels = new();
    private static readonly Remembered<SolarHum> Setting = new(SolarVolume.Parse);
    private static bool _patched;
    private static bool _testCall;
    private static int _fromGame;
    private static SolarHum _hum = SolarVolume.Default;

    public string Name => "solar panel sound";
    public float Rest => 0.1f;

    public void Update(float now)
    {
        var hum = Setting.Of(Settings.SolarSound.Value);
        if (hum == _hum)
            return;
        _hum = hum;
        ApplyAll();
    }

    public void Reset()
    {
        Safe.Reset();
        Panels.Clear();
        Book.Clear();
        _fromGame = 0;
    }

    public static void Patch(HarmonyLib.Harmony harmony)
    {
        _hum = SolarVolume.Parse(Settings.SolarSound.Value);
        try
        {
            var target = AccessTools.Method(typeof(SolarPanel), nameof(SolarPanel.UpdateSfx))
                         ?? throw new MissingMethodException(nameof(SolarPanel), nameof(SolarPanel.UpdateSfx));
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(SolarSound).GetMethod(nameof(AfterPanelSound), BindingFlags.NonPublic | BindingFlags.Static)));
            _patched = true;
        }
        catch (Exception e)
        {
            CoreLog.Fail($"solar panel sound stays as in the game: {e}");
        }
    }

    private static void AfterPanelSound(SolarPanel __instance) => Guarded(() =>
    {
        if (!_testCall)
            _fromGame++;
        Panels[__instance.Pointer] = __instance;
        ApplyTo(__instance);
    });

    private static void ApplyTo(SolarPanel panel)
    {
        Apply(panel._activeSfxEventInstance);
        Apply(panel._batterySfxEventInstance);
    }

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
        var wanted = Book.Apply(sound.handle, current, SolarVolume.Factor(_hum));
        if (wanted != current)
            sound.setVolume(wanted);
    }

    private static void ApplyAll() => Guarded(() =>
    {
        // Forgets those the game has removed.
        foreach (var key in Panels.Where(p => p.Value == null).Select(p => p.Key).ToList())
            Panels.Remove(key);
        foreach (var panel in Panels.Values)
            ApplyTo(panel);
    });

    // ----- Test console: "core solar ..." -----

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (words.FirstOrDefault())
        {
            case "place":
                return Place();
            case "game":
                // Calls of the test itself are not counted.
                return $"{(_fromGame > 0 ? "PASS" : "FAIL")} the game itself updated a panel's sound {_fromGame} times";
            case "battery":
                return Battery();
            case "report":
                return Report(words.Length > 1 && words[1] == "plain");
            case "set" when words.Length > 1 && Enum.TryParse<SolarHum>(words[1], true, out var hum):
                Settings.SolarSound.Value = hum.ToString();
                _hum = hum;
                ApplyAll();
                return $"PASS solar panel sound: {hum}";
            default:
                return "FAIL core solar place, game, battery, report, report plain, set asingame, set quieter30, set silent";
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

    /// <summary>
    /// Gives the nearest panel the battery upgrade and so its second hum. Works on each PC for itself.
    /// </summary>
    private static string Battery()
    {
        if (!LocalPlayer.IsInWorld)
            return "FAIL not in a world";
        var panel = AllPanels().FirstOrDefault()?.GetComponentInChildren<SolarPanel>();
        if (panel == null)
            return "FAIL no panel";
        panel.HasBatteryUpgrade = true;
        _testCall = true;
        try
        {
            panel.UpdateSfx();
            var how = "the game's method started it, called by the test";
            if (!Playing(panel._batterySfxEventInstance))
            {
                // So that the volume can still be measured. Which condition of the game was missing is in the answer.
                how = "THE GAME DID NOT START IT, the test did";
                if (!FMOD_StudioSystem.TryGetInstance(out var studio, false))
                    return "FAIL no sound system";
                var sound = studio.GetEvent(panel._batterySfx);
                if (!sound.isValid())
                    return $"FAIL no sound \"{panel._batterySfx}\"";
                sound.set3DAttributes(FMODUnity.RuntimeUtils.To3DAttributes(panel.transform.position));
                sound.start();
                panel._batterySfxEventInstance = sound;
                Panels[panel.Pointer] = panel;
                Apply(sound);
            }

            var verdict = Playing(panel._batterySfxEventInstance) ? "PASS" : "FAIL";
            return FormattableString.Invariant($"{verdict} battery upgrade on, \"{panel._batterySfx}\": {how}, power {panel.CurrentPowerOutput:0} W");
        }
        finally
        {
            _testCall = false;
        }
    }

    private static bool Playing(EventInstance sound)
    {
        if (!sound.isValid())
            return false;
        sound.getPlaybackState(out var state);
        return state != PLAYBACK_STATE.STOPPED;
    }

    /// <summary>Every sound on every panel with the game's volume and the one it has now.</summary>
    /// <param name="plain">A panel without battery upgrade: no sound is as it should be.</param>
    private static string Report(bool plain)
    {
        if (!LocalPlayer.IsInWorld)
            return "FAIL not in a world";
        var factor = SolarVolume.Factor(_hum);
        var text = new StringBuilder();
        int panels = 0, playing = 0, wrong = 0;

        void Line(string kind, string path, EventInstance sound, string why = "")
        {
            if (!sound.isValid())
            {
                text.AppendLine($"  {kind} \"{path}\": not playing{why}");
                return;
            }

            sound.getVolume(out var now);
            sound.getPlaybackState(out var state);
            if (state == PLAYBACK_STATE.STOPPED)
            {
                text.AppendLine($"  {kind} \"{path}\": stopped{why}");
                return;
            }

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
            {
                var why = panel._powerGrid == null ? ", on no power grid" : panel._isActive ? "" : ", not at work";
                Line("grid loop", panel._activeSfx, panel._activeSfxEventInstance, why);
                Line("battery loop", panel._batterySfx, panel._batterySfxEventInstance, panel.HasBatteryUpgrade ? "" : ", no battery upgrade");
            }
            foreach (var emitter in structure.GetComponentsInChildren<FMOD_StudioEventEmitter>(true))
                Line("emitter", emitter.GetEventPath(), emitter.evt);
            foreach (var emitter in structure.GetComponentsInChildren<SonsFMODEventEmitter>(true))
                Line("emitter", emitter.GetEventPath(), emitter.instance);
        }

        var verdict = (plain ? panels > 0 : playing > 0) && wrong == 0 ? "PASS" : "FAIL";
        var head = FormattableString.Invariant($"{verdict} setting {_hum} (x{factor:0.####}), {panels} panels, {playing} sounds, {wrong} at a wrong volume, patched {_patched}, off {Safe.Off}, updates by the game {_fromGame}");
        return $"{head}\n{text}".TrimEnd();
    }
}
