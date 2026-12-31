using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using InputSystem = Sons.Input.InputSystem;

namespace ExpandedCore;

/// <summary>The window for Kelvin's list: left what he can do, right what he will do, in this order.</summary>
internal static class KelvinScreen
{
    private const float Wide = 1080f, High = 760f, Side = 265f;
    private const float Reach = 5f, CloseAfter = 30f; // He goes on working while his list is open.
    private const int Rows = 8;
    private const float Step = 62f, Top = 220f;

    private static readonly ItemWindow.Button[] Can = new ItemWindow.Button[Rows], Will = new ItemWindow.Button[Rows];
    private static List<KelvinJobs.Choice> _choices = new();
    private static ItemWindow _window;
    private static Text _state;
    private static JobList _list = new();
    private static int _row;
    private static float _nextFill;
    private static bool _padHeld;

    public static bool IsOpen => _window is { IsOpen: true };

    public static void Build()
    {
        if (_window != null || Server.IsDedicated)
            return;
        _window = new ItemWindow("Expanded Kelvin window", Wide, High, 892);
        MapArt.Words(_window.Body, "title", "Kelvin's list", 32, ItemWindow.Words, 0f, 345f, Wide - 60f, 44f, TextAnchor.MiddleCenter);
        MapArt.Words(_window.Body, "can", "He can do", 24, ItemWindow.Words, -Side, 285f, 480f, 34f, TextAnchor.MiddleLeft);
        MapArt.Words(_window.Body, "will", "He will do, from top to bottom", 24, ItemWindow.Words, Side, 285f, 480f, 34f, TextAnchor.MiddleLeft);
        MapArt.Picture(_window.Body, "line", MapArt.Plain, ItemWindow.Edge, 0f, 20f, 3f, 560f);
        for (var i = 0; i < Rows; i++)
        {
            var row = i;
            Can[i] = _window.AddButton($"can{i + 1}", "", -Side, Top - i * Step, 480f, () => Add(row));
            Will[i] = _window.AddButton($"will{i + 1}", "", Side, Top - i * Step, 480f, () => Ask($"remove {row}"), () => _list.Runs && _list.At == row);
        }

        _state = MapArt.Words(_window.Body, "state", "", 20, ItemWindow.Quiet, 0f, -262f, Wide - 60f, 28f, TextAnchor.MiddleCenter);
        _window.AddButton("up", "<", -470f, -310f, 80f, () => Scroll(-1));
        _window.AddButton("down", ">", -380f, -310f, 80f, () => Scroll(1));
        _window.AddButton("start", "Start", -200f, -310f, 220f, () => Ask(_list.Runs ? "stop" : "start"), () => _list.Runs);
        _window.AddButton("repeat", "Again and again", 40f, -310f, 230f, () => Ask("repeat"), () => _list.Repeats);
        _window.AddButton("clear", "Empty it", 250f, -310f, 170f, () => Ask("clear"));
        _window.AddButton("close", "Close", 430f, -310f, 170f, _window.Close);
        _window.Finish();
    }

    /// <summary>The key, or both sticks pressed on a gamepad.</summary>
    public static void FromKey()
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld || _window == null)
            return;
        if (IsOpen)
            _window.Close();
        else if (Open() is { } problem && Kelvin.NearMe() < 3f * Reach)
            SonsSdk.SonsTools.ShowMessage(problem, 3f);
    }

    private static string Open()
    {
        if (!Settings.KelvinOn)
            return "The host has switched this off.";
        if (Kelvin.NearMe() is not < Reach)
            return "Go closer to Kelvin.";
        if (_window.IsBusy || MapScreen.IsBusy || TradeScreen.IsBusy || CartScreen.IsBusy || InputSystem.GetState(InputState.Chat) || InputSystem.GetState(InputState.Console) || InputSystem.GetState(InputState.TextInput) || Time.timeScale == 0f)
            return "Not now.";
        var him = Sons.Ai.Vail.VailActorManager.FindActiveActor(Sons.Ai.Vail.VailActorTypeId.Robby);
        _choices = KelvinJobs.Choices(KelvinOrders.Of(him));
        _row = 0;
        Fill();
        _window.Open(Can[0].Area.center);
        Draw();
        return null;
    }

    public static void CloseNow() => _window?.CloseNow();

    public static void Update()
    {
        if (_window == null)
            return;
        if (!_window.IsBusy)
        {
            var pad = Gamepad.current;
            var held = pad != null && pad.leftStickButton.isPressed && pad.rightStickButton.isPressed;
            if (held && !_padHeld && !VirginiaOrder.IsMeant && Kelvin.NearMe() < Reach)
                FromKey();
            _padHeld = held;
            return;
        }

        if (IsOpen && Kelvin.NearMe() is not < CloseAfter)
        {
            _window.Close();
            return;
        }

        if (_window.Next() is not { } hands)
            return;
        if (hands.Cancel)
        {
            _window.Close();
            return;
        }

        if (hands.Scroll != 0)
            Scroll(-hands.Scroll);
        _window.Pick(hands);
        if (!IsOpen)
            return;
        if (Time.unscaledTime >= _nextFill)
            Fill();
        Draw();
    }

    private static void Scroll(int by)
    {
        _row = Mathf.Clamp(_row + by * (Rows / 2), 0, Math.Max(0, _choices.Count - Rows));
        Fill();
    }

    private static void Add(int row)
    {
        if (_row + row < _choices.Count)
            Ask($"add {_choices[_row + row].Step}");
    }

    private static void Ask(string what)
    {
        if (KelvinJobs.Ask(what) is { } problem)
            _window.Say(problem);
        Fill();
    }

    /// <summary>What the host answered to a guest.</summary>
    public static void Say(string problem)
    {
        if (IsOpen)
            _window.Say(problem);
    }

    private static void Fill()
    {
        _nextFill = Time.unscaledTime + 0.3f;
        _list = KelvinJobs.Seen;
        for (var i = 0; i < Rows; i++)
        {
            Set(Can[i], _row + i < _choices.Count ? _choices[_row + i].Name : null);
            Set(Will[i], i < _list.Steps.Count ? $"{i + 1}. {_choices.FirstOrDefault(c => c.Step == _list.Steps[i])?.Name ?? "?"}" : null);
        }

        ItemWindow.SetText(_state, _list.Steps.Count == 0 ? "Click on the left to add something, on the right to take it away." : _list.Runs ? $"He is at number {_list.At + 1}. Any order from the notepad ends the list." : "Press Start when the list is complete.");
    }

    private static void Set(ItemWindow.Button button, string text)
    {
        ItemWindow.SetActive(button.Back.gameObject, text != null);
        ItemWindow.SetText(button.Text, text == null ? "" : text.Length > 38 ? text[..37] + "." : text);
    }

    private static void Draw() => _window.Draw("A: choose   LT RT: scroll   B: close", "Click: choose   Wheel: scroll   E or Esc: close");

    // ---- tests ----

    public static string Test(string what)
    {
        if (_window == null)
            return "FAIL the window is not built yet";
        var words = what.Split(' ', 2);
        switch (words[0])
        {
            case "open":
                return Open() is { } problem ? $"FAIL {problem}" : $"PASS open, {_choices.Count} things he can do";
            case "close":
                _window.Close();
                return "PASS closed";
            case "press" when words.Length == 2:
                return _window.Press(words[1], null, false);
            case "has" when words.Length == 2 && int.TryParse(words[1], out var count):
                return $"{(KelvinJobs.Seen.Steps.Count == count ? "PASS" : "FAIL")} {KelvinJobs.Describe()}";
            default:
                return $"INFO {(IsOpen ? "open" : "closed")}, {KelvinJobs.Describe()}";
        }
    }
}
