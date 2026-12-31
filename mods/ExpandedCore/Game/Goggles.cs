using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Gameplay;
using Sons.Multiplayer;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;
using InputSystem = Sons.Input.InputSystem;

namespace ExpandedCore;

/// <summary>
/// Makes the game's own night vision goggles useful: brighter, a weak lamp only the wearer sees, a rounded dark edge as if looking through them,
/// and a second mode that shows what is warm (<see cref="ThermalView"/>). Item, battery, model and putting them on stay the game's.
/// Everything lies on top of the game's look and only exists for the player who wears them. Off, it is one question per frame.
/// </summary>
internal sealed class Goggles : IFeature
{
    private const float OverTheGame = 10f; // Added to the priority of the game's own look.
    private const float ThermalSaturation = -45f;
    private const float LampAngle = 85f;
    private const float LampRange = 45f;
    private const float LampLumen = 400f;
    private const float DarkEvery = 0.5f;
    private const float UnderGroundFrom = 3f;

    public static readonly Type[] GameTypes =
    {
        typeof(NightVisionGoggles), typeof(NightVisionGogglesItemController), typeof(Volume), typeof(VolumeProfile), typeof(ColorAdjustments),
        typeof(CustomPassVolume), typeof(DrawRenderersCustomPass), typeof(MaterialPropertyBlock), typeof(HDAdditionalLightData), typeof(RawImage), typeof(Gamepad),
    };

    /// <summary>What the settings said when the look was made.</summary>
    private readonly record struct Look(bool Thermal, int Edge, int Brightness, int Heat, bool Lamp);

    private static NightVisionGoggles _goggles;
    private static GameObject _theirs;
    private static GameObject _look;
    private static GameObject _lamp;
    private static RawImage _edge;
    private static Texture2D _edgePicture;
    private static int _edgeMade = -1;
    private static VolumeProfile _profile;
    private static ColorAdjustments _colors;
    private static readonly List<Graphic> TheirEdge = new();
    private static readonly ThermalView Heat = new();
    private static readonly BothPressed BothBumpers = new();
    private static float _gameExposure;
    private static Look _shown;
    private static bool _on;
    private static bool _enabled = true;
    private static bool _thermal;
    private static bool _dark; // Under the ground, where not even the moon shines.
    private static bool _darkForTest;
    private static float _nextDark;
    private static int _switches;

    public string Name => "goggles";
    public float Rest => _on ? 0f : 0.1f;

    public string Doing { get; private set; } = "";

    private static Look Wanted => new(_thermal, Settings.GoggleEdge.Value, Settings.GoggleBrightness.Value, Settings.GoggleHeat.Value, Settings.GoggleLamp.Value);

    private static bool Worn => _theirs != null && _theirs.activeInHierarchy;

    /// <summary>For the key. Not while typing or in a menu. With the GPS in the hand the same key opens its map.</summary>
    internal static void SwitchKey()
    {
        if (_on && Playing && MapDevice.InHand == null)
            Switch();
    }

    private static bool Playing => LocalPlayer.IsInWorld && !InputSystem.GetState(InputState.Chat) && !InputSystem.GetState(InputState.Console) && !InputSystem.GetState(InputState.TextInput);

    private static void Switch()
    {
        _thermal = !_thermal;
        _switches++;
    }

    public bool Prepare()
    {
        if (!LocalPlayer.IsInWorld)
            return false;
        Make();
        return true;
    }

    public void Reset()
    {
        if (_on)
            Show(false);
        Heat.Destroy();
        foreach (var made in new UnityEngine.Object[] { _look, _lamp, _edge == null ? null : _edge.gameObject, _edgePicture, _profile })
        {
            if (made != null)
                UnityEngine.Object.Destroy(made);
        }

        (_goggles, _theirs, _look, _lamp, _edge, _edgePicture, _profile, _colors) = (null, null, null, null, null, null, null, null);
        TheirEdge.Clear();
        _edgeMade = -1;
        (_thermal, _dark, _darkForTest) = (false, false, false);
        _nextDark = 0f;
        _switches = 0;
    }

    public void Update(float now)
    {
        var on = Worn && Settings.Goggles.Value;
        if (on != _on)
        {
            Doing = on ? "putting on" : "taking off";
            Show(on);
        }

        if (Settings.Goggles.Value != _enabled)
        {
            _enabled = Settings.Goggles.Value;
            ShowEdge(on);
        }

        if (!on)
            return;
        var pad = Gamepad.current;
        if (pad != null && BothBumpers.Look(pad.leftShoulder.isPressed, pad.rightShoulder.isPressed) && Playing && !Bumpers.InCart)
            Switch();
        if (Wanted != _shown)
        {
            Doing = "changing the look";
            Apply();
        }

        if (now >= _nextDark)
        {
            _nextDark = now + DarkEvery;
            _dark = UnderGround();
            ShowLamp();
        }

        if (!_thermal)
            return;
        Doing = "warm ones";
        Heat.Update(now, _shown.Heat, GoggleRules.Exposure(_shown.Brightness));
    }

    // ---- the look ----

    private static void Make()
    {
        _goggles = LocalPlayer.Transform.root.GetComponentInChildren<NightVisionGoggles>(true);
        if (_goggles == null)
            _goggles = UnityEngine.Object.FindObjectOfType<NightVisionGoggles>(true);
        if (_goggles == null || _goggles._volume == null)
        {
            CoreLog.Fail("goggles: the game's night vision was not found, it stays as in the game");
            return;
        }

        var volume = _goggles._volume;
        _theirs = volume.gameObject;
        ReadTheirLook(volume);
        MakeVolume(volume);
        MakeEdge();
        MakeLamp();
        Heat.Make();
    }

    private static void ReadTheirLook(Volume volume)
    {
        _gameExposure = 0f;
        var profile = volume.sharedProfile;
        if (profile == null)
            return;
        foreach (var part in profile.components)
        {
            if (part != null && part.TryCast<ColorAdjustments>() is { } colors && colors.active && colors.postExposure.overrideState)
                _gameExposure = colors.postExposure.value;
        }
    }

    private static void MakeVolume(Volume theirs)
    {
        _look = new GameObject("Expanded goggles") { layer = theirs.gameObject.layer };
        _look.SetActive(false);
        _look.transform.SetParent(theirs.transform.parent, false);
        _profile = ScriptableObject.CreateInstance<VolumeProfile>();
        _profile.hideFlags = HideFlags.HideAndDontSave;
        _colors = _profile.Add(Il2CppType.Of<ColorAdjustments>(), false).Cast<ColorAdjustments>();
        // Both only hide things in the dark.
        var bloom = _profile.Add(Il2CppType.Of<Bloom>(), false).Cast<Bloom>();
        Set(bloom.intensity, 0.05f);
        var grain = _profile.Add(Il2CppType.Of<FilmGrain>(), false).Cast<FilmGrain>();
        Set(grain.intensity, 0.1f);
        var volume = _look.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = theirs.priority + OverTheGame;
        volume.weight = 1f;
        volume.sharedProfile = _profile;
    }

    private static void Set(FloatParameter parameter, float value)
    {
        parameter.overrideState = true;
        parameter.value = value;
    }

    /// <summary>Lies where the game shows its own edge, so it fades with it and stays behind the battery.</summary>
    private static void MakeEdge()
    {
        foreach (var part in new[] { _goggles._nightVisionGogglesOutline, _goggles._leftPad, _goggles._rightPad })
        {
            var graphic = part == null ? null : part.GetComponent<Graphic>();
            if (graphic != null)
                TheirEdge.Add(graphic);
        }

        if (_goggles._canvasGroup == null)
        {
            CoreLog.Fail("goggles: no place for the edge was found");
            return;
        }

        var picture = new GameObject("Expanded goggles edge");
        picture.transform.SetParent(_goggles._canvasGroup.transform, false);
        picture.transform.SetAsFirstSibling();
        _edge = picture.AddComponent<RawImage>();
        _edge.raycastTarget = false;
        var place = _edge.rectTransform;
        place.anchorMin = Vector2.zero;
        place.anchorMax = Vector2.one;
        place.offsetMin = Vector2.zero;
        place.offsetMax = Vector2.zero;
        _edgePicture = new Texture2D(GoggleRules.EdgeWidth, GoggleRules.EdgeHeight, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
        };
        _edge.texture = _edgePicture;
        PaintEdge(Settings.GoggleEdge.Value);
        picture.SetActive(false);
    }

    private static void PaintEdge(int percent)
    {
        if (_edge == null || _edgeMade == percent)
            return;
        _edgeMade = percent;
        var black = GoggleRules.EdgePicture(percent);
        var points = new Color32[black.Length];
        for (var i = 0; i < black.Length; i++)
            points[i] = new Color32(0, 0, 0, black[i]);
        // Handed over as a whole: one by one each point is a call into the game.
        _edgePicture.SetPixels32(new Il2CppStructArray<Color32>(points));
        _edgePicture.Apply(false);
    }

    /// <summary>Real goggles have an infrared lamp. Without one a cave without any light stays black, however bright the picture is made.
    /// Outside it is off: there the picture is even clearer without it (seen in test-run352). No shadows: they cost.</summary>
    private static void MakeLamp()
    {
        _lamp = new GameObject("Expanded goggles lamp");
        _lamp.SetActive(false);
        _lamp.transform.SetParent(LocalPlayer.MainCamTr, false);
        var light = _lamp.AddHDLight(HDLightTypeAndShape.ConeSpot);
        light.SetSpotAngle(LampAngle, 20f);
        light.SetRange(LampRange);
        light.SetIntensity(LampLumen, LightUnit.Lumen);
        light.EnableShadows(false);
        light.affectsVolumetric = false;
        light.affectSpecular = false;
    }

    private static bool UnderGround()
    {
        var place = LocalPlayer.Transform.position;
        return LocalPlayer.IsInCaves || place.y < Endnight.Environment.TerrainUtilities.GetTerrainPosition(place).y - UnderGroundFrom;
    }

    private static void ShowLamp()
    {
        var lit = _on && _shown.Lamp && (_dark || _darkForTest);
        if (_lamp != null && _lamp.activeSelf != lit)
            _lamp.SetActive(lit);
    }

    private static void Show(bool on)
    {
        _on = on;
        if (on)
            Apply();
        else
            Heat.Show(false);
        if (_look != null)
            _look.SetActive(on);
        _nextDark = 0f;
        ShowLamp();
        ShowEdge(on);
    }

    /// <summary>The game fades its goggles out after they are off, and shows its own edge again if this feature was switched off.</summary>
    private static void ShowEdge(bool on)
    {
        if (_edge == null)
            return;
        var ours = on || Settings.Goggles.Value;
        _edge.gameObject.SetActive(ours && _shown.Edge > 0);
        foreach (var graphic in TheirEdge)
        {
            if (graphic != null)
                graphic.enabled = !ours;
        }
    }

    private static void Apply()
    {
        _shown = Wanted;
        if (_colors != null)
        {
            Set(_colors.postExposure, _gameExposure + GoggleRules.Exposure(_shown.Brightness));
            // Less color around the warm ones makes them stand out. Not all of it, else they turn grey too.
            _colors.saturation.overrideState = _shown.Thermal;
            _colors.saturation.value = ThermalSaturation;
        }

        PaintEdge(_shown.Edge);
        ShowEdge(true);
        ShowLamp();
        Heat.Show(_shown.Thermal);
    }

    // ---- tests ----

    internal static string Test(string text)
    {
        if (!LocalPlayer.IsInWorld)
            return "FAIL the player is not in a world";
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var word = words.Length > 1 ? words[1] : "";
        var number = int.TryParse(word, out var n) ? n : 0;
        var state = FormattableString.Invariant($"worn {Worn}, ours {(_on ? "on" : "off")}, {(_thermal ? "thermal" : "night vision")}, edge {_shown.Edge}, brightness {_shown.Brightness} (exposure {(_colors == null ? 0f : _colors.postExposure.value):0.0}, the game's {_gameExposure:0.0}), lamp {(_lamp != null && _lamp.activeInHierarchy ? "on" : "off")}, under the ground {_dark}, switched {_switches} times; {Heat.Describe()}");
        switch (words.FirstOrDefault())
        {
            case "status":
                return $"INFO {state}";
            case "found":
                return $"{(_goggles != null && _look != null && _edge != null && _lamp != null ? "PASS" : "FAIL")} goggles {_goggles != null}, look {_look != null}, edge {_edge != null}, lamp {_lamp != null}; {Heat.Describe()}";
            case "worn":
                return $"{(_on && _look != null && _look.activeInHierarchy ? "PASS" : "FAIL")} {state}";
            case "clean":
                // Nothing may be left that costs time or changes the picture.
                return $"{(!_on && !(_look != null && _look.activeInHierarchy) && !(_lamp != null && _lamp.activeInHierarchy) && Heat.Clean ? "PASS" : "FAIL")} {state}";
            case "feature":
                Settings.Goggles.Value = word == "on";
                return $"PASS better goggles {word}";
            case "mode":
                if (word is not ("night" or "thermal"))
                    return "FAIL core goggles mode night or thermal";
                _thermal = word == "thermal";
                return $"PASS {word}";
            case "edge":
                Settings.GoggleEdge.Value = number;
                return $"PASS edge {number}";
            case "bright":
                Settings.GoggleBrightness.Value = number;
                return $"PASS brightness {number}";
            case "heat":
                Settings.GoggleHeat.Value = number;
                return $"PASS heat {number}";
            case "dark":
                // As if under the ground.
                _darkForTest = word == "on";
                ShowLamp();
                return $"PASS {state}";
            case "lamp":
                Settings.GoggleLamp.Value = word == "on";
                return $"PASS lamp {word}";
            case "method":
                return Heat.UseMethod(word);
            case "marked":
                // enemy 3, friend 1, animal 1
                if (!Enum.TryParse<Warmth>(word, true, out var kind))
                    return "FAIL core goggles marked enemy 3";
                var least = words.Length > 2 && int.TryParse(words[2], out var l) ? l : 1;
                return $"{(_on && _thermal && Heat.Count(kind) >= least ? "PASS" : "FAIL")} {Heat.Count(kind)} warm: {kind}; {state}";
            case "look":
                return DescribeTheirLook();
            case "seen":
                return Seen();
            default:
                return "FAIL core goggles status, found, worn, clean, feature on, mode thermal, edge 100, bright 4, heat 60, lamp on, dark on, method paint, marked enemy 3, look, seen";
        }
    }

    /// <summary>What the game's own goggles do to the picture, to choose good numbers for ours.</summary>
    private static string DescribeTheirLook()
    {
        if (_goggles == null || _goggles._volume == null)
            return "FAIL the game's goggles were not found";
        var volume = _goggles._volume;
        var profile = volume.sharedProfile;
        CoreLog.Info($"goggles: the game's look: priority {volume.priority}, weight {volume.weight}, layer {volume.gameObject.layer}, {(profile == null ? 0 : profile.components.Count)} parts");
        if (profile != null)
        {
            foreach (var part in profile.components)
            {
                if (part == null)
                    continue;
                var set = new List<string>();
                for (var type = part.GetIl2CppType(); type != null && type.Name != nameof(VolumeComponent); type = type.BaseType)
                {
                    foreach (var field in type.GetFields())
                    {
                        var parameter = field.GetValue(part)?.TryCast<VolumeParameter>();
                        if (parameter != null && parameter.overrideState)
                            set.Add($"{field.Name} {parameter.ToString()}");
                    }
                }

                CoreLog.Info($"goggles: {part.GetIl2CppType().Name}, active {part.active}: {string.Join(", ", set)}");
            }
        }

        foreach (var graphic in TheirEdge)
            CoreLog.Info($"goggles: the game's edge: {graphic.gameObject.name}, {graphic.GetIl2CppType().Name}, {graphic.rectTransform.rect.width:0} x {graphic.rectTransform.rect.height:0}");
        return "INFO the numbers are in core.log";
    }

    /// <summary>On the PC of a friend: is the game's model on the wearer's head?</summary>
    private static string Seen()
    {
        var found = new List<string>();
        var visible = 0;
        foreach (var entity in MultiplayerUtilities._playerEntities)
        {
            if (entity == null || entity.gameObject == LocalPlayer.GameObject || entity.isOwner)
                continue;
            foreach (var item in entity.GetComponentsInChildren<NightVisionGogglesItemController>(true))
            {
                foreach (var part in item.GetComponentsInChildren<Renderer>(true))
                {
                    var shown = part.enabled && part.gameObject.activeInHierarchy && part.shadowCastingMode != ShadowCastingMode.ShadowsOnly;
                    visible += shown ? 1 : 0;
                    found.Add($"{part.gameObject.name} {(shown ? "visible" : $"hidden (enabled {part.enabled}, active {part.gameObject.activeInHierarchy}, shadows {part.shadowCastingMode})")}, {Vector3.Distance(part.bounds.center, entity.transform.position):0.0} m above the feet");
                }
            }
        }

        return $"{(visible > 0 ? "PASS" : "FAIL")} the friend's goggles: {(found.Count == 0 ? "no model on any other player" : string.Join("; ", found))}";
    }
}
