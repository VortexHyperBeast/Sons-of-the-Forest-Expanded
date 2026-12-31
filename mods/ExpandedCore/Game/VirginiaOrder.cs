using Sons.Ai.Vail;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using InputSystem = Sons.Input.InputSystem;

namespace ExpandedCore;

/// <summary>
/// "Hold your fire" and "you may shoot": any player who is near enough for her to hear it can tell Virginia. There is one order for everybody,
/// the host keeps it, also in the world, and every player reads it when it changes. What she makes of it is in <see cref="VirginiaFight"/>.
/// </summary>
internal static class VirginiaOrder
{
    private const string DataName = "virginia-order", SharedName = "virginia-order", TalkName = "virginia-order";
    private const float PromptWithin = 4f, PromptLook = 0.9f, PadLook = 0.97f;
    private const float LooksEvery = 0.2f, AskedAgain = 0.5f, HeadHeight = 1.4f;
    private const float FromBottom = 250f, Wide = 900f, High = 46f;

    private static GameObject _root;
    private static RectTransform _panel;
    private static Text _text;
    private static string _shown = "";
    private static float _nextLook, _stareUntil;
    private static float _changedAt = float.NegativeInfinity;
    private static bool _padHeld;

    /// <summary>On the host: she may not shoot.</summary>
    public static bool Holds { get; private set; }

    /// <summary>What every PC knows. Null: the host has none of this.</summary>
    private static bool? Known => VirginiaRules.OrderOf(Session.State.Get(SharedName));

    /// <summary>This player looks at her, so both sticks of a gamepad mean her and not Kelvin.</summary>
    public static bool IsMeant { get; private set; }

    public static bool Visible => _root != null && _root.activeSelf;

    public static void Init()
    {
        Session.OnRequest(TalkName, (_, text) =>
        {
            // From another PC: nothing but the two known words does anything.
            if (VirginiaRules.OrderOf(text) is { } hold)
                Give(hold);
        });
    }

    public static void Reset()
    {
        Hide();
        Holds = _padHeld = IsMeant = false;
        (_nextLook, _stareUntil, _changedAt) = (0f, 0f, float.NegativeInfinity);
    }

    // ---- the host ----

    /// <summary>A world was loaded. An old order is easily forgotten, so she says it again.</summary>
    public static void Read()
    {
        Holds = VirginiaRules.OrderOf(Worlds.Data.Parts.GetValueOrDefault(DataName)) == true;
        Publish();
        if (Holds)
            Virginia.Tell("Virginia still holds her fire.");
    }

    private static void Give(bool hold)
    {
        var now = Time.realtimeSinceStartup;
        if (!Virginia.On || hold == Holds || now - _changedAt < AskedAgain)
            return;
        _changedAt = now;
        Holds = hold;
        Worlds.Data.Parts[DataName] = VirginiaRules.OrderText(hold);
        Publish();
        Virginia.Tell(hold ? "Virginia holds her fire." : "Virginia may shoot again.");
    }

    /// <summary>Guests offer the order only while they know one.</summary>
    public static void Publish() => Session.State.Set(SharedName, Virginia.On ? VirginiaRules.OrderText(Holds) : "");

    // ---- every player ----

    public static void Build()
    {
        if (_root != null || Server.IsDedicated)
            return;
        _root = new GameObject("Expanded Virginia prompt") { layer = LayerMask.NameToLayer("UI") };
        _root.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1f;
        _panel = MapArt.Panel(_root.transform, "back", new Color(0.1f, 0.095f, 0.085f, 0.7f), 0f, FromBottom - 540f, Wide, High, 12f).rectTransform;
        _text = MapArt.Words(_root.transform, "text", "", 24, ItemWindow.Words, 0f, FromBottom - 540f, Wide, High, TextAnchor.MiddleCenter);
    }

    private static VailActor Her()
    {
        var her = VailActorManager.FindActiveActor(VailActorTypeId.Virginia);
        return her == null || !her.isActiveAndEnabled || her.IsDead() ? null : her;
    }

    /// <summary>Not in a menu or while somebody writes. On the ground the controls are off, but then it matters most.</summary>
    private static bool HandsFree => LocalPlayer.IsInWorld && Time.timeScale > 0f && (InputSystem.InputMapping.@default.enabled || Team.IsDown);

    /// <summary>Only in tests: this player looks at her.</summary>
    public static bool IsStaring => _stareUntil > Time.realtimeSinceStartup;

    /// <summary>Every frame while she is meant, otherwise a few times a second.</summary>
    public static void Update(float now)
    {
        var known = Known;
        if (known == null || !LocalPlayer.IsInWorld)
        {
            Hide();
            IsMeant = false;
            return;
        }

        if (now < _stareUntil && Her() is { } stared)
            PlayerView.Stare(stared.transform.position + Vector3.up * HeadHeight);
        if (now >= _nextLook)
        {
            _nextLook = now + LooksEvery;
            Look(known.Value);
        }

        var pad = Gamepad.current;
        var held = pad != null && pad.leftStickButton.isPressed && pad.rightStickButton.isPressed;
        if (held && !_padHeld && IsMeant)
            Press();
        _padHeld = held;
    }

    private static void Look(bool holds)
    {
        var her = HandsFree ? Her() : null;
        var eye = LocalPlayer.MainCamTr;
        if (her == null || eye == null)
        {
            Hide();
            IsMeant = false;
            return;
        }

        var way = her.transform.position + Vector3.up * HeadHeight - eye.position;
        var (away, straight) = (way.magnitude, Vector3.Dot(way.normalized, eye.forward));
        var close = away < PromptWithin && straight > PromptLook;
        IsMeant = close || (away < VirginiaRules.HearsAt && straight > PadLook);
        if (close && her.IsArmed() && !her.IsDying())
            Show($"[{(InputSystem.IsGamePad ? "Both sticks" : (Settings.HoldFireKey.Value ?? "").Split('/')[^1].ToUpperInvariant())}]  {(holds ? "Virginia, you may shoot" : "Virginia, hold your fire")}");
        else
            Hide();
    }

    private static void Show(string text)
    {
        if (_root == null)
            return;
        if (text != _shown)
        {
            _text.text = _shown = text;
            _panel.sizeDelta = new Vector2(_text.preferredWidth + 50f, High);
        }

        if (!_root.activeSelf)
            _root.SetActive(true);
    }

    private static void Hide()
    {
        if (Visible)
            _root.SetActive(false);
    }

    public static void FromKey()
    {
        if (Session.Ready)
            Press();
    }

    /// <returns>False: nobody heard it.</returns>
    private static bool Press()
    {
        if (Known is not { } holds || !HandsFree || Her() is not { } her)
            return false;
        if (Vector3.Distance(her.transform.position, LocalPlayer.Transform.position) > VirginiaRules.HearsAt)
        {
            SonsTools.ShowMessage("Virginia is too far away to hear you.", 3f);
            return false;
        }

        if (BoltNetwork.isClient)
            return Session.Ask(TalkName, VirginiaRules.OrderText(!holds));
        Give(!holds);
        return true;
    }

    // ---- tests ----

    /// <summary>The same on the host and on a guest.</summary>
    public static string Test(string[] words)
    {
        switch (words.ElementAtOrDefault(1))
        {
            case "press":
                return Press() ? "PASS she was told" : $"FAIL nobody heard it: order {Describe()}, hands free {HandsFree}, she is {(Her() == null ? "not here" : "here")}";
            case "hold" or "free":
                return $"{(Known == (words[1] == "hold") ? "PASS" : "FAIL")} order {Describe()}";
            case "quiet" or "ends":
                // For tests of others: from any distance, without the prompt.
                if (BoltNetwork.isClient)
                    return "FAIL only the host";
                _changedAt = float.NegativeInfinity;
                Give(words[1] == "quiet");
                return $"{(Holds == (words[1] == "quiet") ? "PASS" : "FAIL")} order {Describe()}";
            case "look":
                _stareUntil = Time.realtimeSinceStartup + 6f;
                return Her() == null ? "FAIL she is not near a player" : "PASS looks at her for 6 s";
            case "prompt":
                return $"{(Visible ? "PASS" : "FAIL")} {(Visible ? $"\"{_shown}\"" : $"(not to be seen), armed {Her()?.IsArmed()}")}";
            case "garbage":
                var before = Known;
                foreach (var bad in new[] { "", "HOLD", "shoot everybody", new string('x', 900) })
                {
                    if (BoltNetwork.isClient)
                        Session.Ask(TalkName, bad);
                    else if (VirginiaRules.OrderOf(bad) != null)
                        return "FAIL took a wrong word";
                }

                return $"PASS sent, order before {before}";
            default:
                return "FAIL core virginia order press, hold, free, quiet, ends, look, prompt, garbage";
        }
    }

    public static string Describe() => Known switch { true => "hold fire", false => "may shoot", _ => "none, switched off" };
}
