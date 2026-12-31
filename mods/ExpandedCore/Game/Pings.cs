using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ExpandedCore;

/// <summary>
/// One key shows the others a place: where this player looks, at their own feet "come here", on the ground "I need help". It is on everybody's
/// map for a minute, in the same layer as the markings, and one line says how far and where. Nothing appears in the world itself.
/// </summary>
internal sealed class Pings : IFeature
{
    private const string TalkName = "ping", SharedName = "ping:", KeyOnMap = "ping:";
    private const float Reach = 600f, AtFeet = 4f, LookEvery = 0.5f;

    private static readonly PingBook Book = new();
    private static readonly Dictionary<string, Ping> Shown = new();
    private static readonly PadHold Hold = new();
    private static bool _pressed;
    private static bool _ready;
    private static string _said = "";
    private float _nextLook;

    public string Name => "pings";
    public float Rest => _pressed || MapScreen.IsOpen ? 0f : 0.1f;
    public string Doing { get; private set; } = "";

    public static void Init()
    {
        Session.OnRequest(TalkName, (who, text) => Add(who, Ping.Read(text)));
        Session.State.Changed += (name, value) =>
        {
            if (name.StartsWith(SharedName, StringComparison.Ordinal))
                Show(name[SharedName.Length..], Ping.Read(value));
        };
        Session.State.Removed += name =>
        {
            foreach (var who in Shown.Keys.Where(w => name == null || name == SharedName + w).ToList())
                Hide(who);
        };
    }

    /// <summary>From the key in the settings, at any time.</summary>
    public static void FromKey() => _pressed = true;

    /// <summary>What the big map says about pings when it opens, null when they are off.</summary>
    public static string OnMapHint(bool pad)
    {
        if (!_ready || !Settings.PingsOn || !BoltNetwork.isRunning)
            return null;
        return $"{(pad ? "Press the right stick" : KeyName())} to show the others the place under the cursor";
    }

    internal static string KeyName() => (Settings.PingKey.Value ?? "").Split('/')[^1].ToUpperInvariant();

    public bool Prepare()
    {
        if (!Session.Ready || !PlayerView.MayPrepare)
            return false;
        _ready = true;
        if (!Server.IsDedicated)
            _ = Target();
        _ = new Ping(PingKind.Look, 0, 0, 0, "x").OnMap();
        return true;
    }

    public void Update(float now)
    {
        var pressed = _pressed;
        _pressed = false;
        if (MapScreen.IsOpen && Gamepad.current is { } pad && pad.rightStickButton.wasPressedThisFrame)
            pressed = true;
        // A line that offers something comes first, RB says yes to it.
        var (held, alone) = Bumpers.Right;
        if (Hold.Look(held, held && alone && !StoragePrompt.IsShown && CatchUp.Offer == null && Bumpers.Free, now))
            pressed = true;
        if (pressed && !CatchUp.TakeKey())
        {
            Doing = "shows a place";
            Press();
        }

        if (now < _nextLook)
            return;
        _nextLook = now + LookEvery;
        Doing = "";
        if (BoltNetwork.isClient)
            return;
        foreach (var who in Book.Over(now))
            Session.State.Remove(SharedName + who);
    }

    public void Reset()
    {
        foreach (var who in Shown.Keys.ToList())
            Hide(who);
        Book.Clear();
        _pressed = _ready = false;
        _nextLook = 0f;
    }

    // ---- pressing ----

    private static void Press()
    {
        // Not while somebody writes in the chat or is in a menu. On the ground the controls are off too, but then it matters most.
        if (!LocalPlayer.IsInWorld || !BoltNetwork.isRunning || !Settings.PingsOn || !(MapScreen.IsOpen || Team.IsDown || Sons.Input.InputSystem.InputMapping.@default.enabled))
            return;
        if (MapScreen.IsOpen)
        {
            if (MapScreen.Pointed is var (x, z))
                Send(PingKind.Look, x, z);
            return;
        }

        var me = LocalPlayer.Transform.position;
        var target = Team.IsDown ? null : Target();
        if (target is { } there && Vector3.Distance(there, me) > AtFeet)
            Send(PingKind.Look, Mathf.RoundToInt(there.x), Mathf.RoundToInt(there.z));
        else
            Send(Team.IsDown ? PingKind.Help : PingKind.Come, Mathf.RoundToInt(me.x), Mathf.RoundToInt(me.z));
    }

    /// <summary>The first solid thing in front of the eyes that is not this player. Null for the sky.</summary>
    private static Vector3? Target()
    {
        var eye = LocalPlayer.MainCamTr;
        if (eye == null)
            return null;
        var (from, left, mine) = (eye.position + eye.forward * 0.4f, Reach, LocalPlayer.Transform.root);
        for (var i = 0; i < 4; i++)
        {
            if (!Physics.Raycast(from, eye.forward, out var hit, left, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return null;
            if (hit.transform.root != mine)
                return hit.point;
            left -= hit.distance + 0.1f;
            from = hit.point + eye.forward * 0.1f;
        }

        return null;
    }

    private static bool Send(PingKind kind, int x, int z)
    {
        if (Math.Abs(x) > Mark.Edge || Math.Abs(z) > Mark.Edge)
            return false;
        var ping = new Ping(kind, x, z, 0, Team.MyName);
        return BoltNetwork.isClient ? Session.Ask(TalkName, ping.ToString()) : Add(Session.Myself, ping);
    }

    // ---- the host ----

    private static bool Add(string who, Ping asked)
    {
        if (!Settings.PingsOn || Book.Add(who, asked, Time.realtimeSinceStartup) is not { } ping)
            return false;
        Session.State.Set(SharedName + who, ping.ToString());
        return true;
    }

    // ---- everybody ----

    private static void Show(string who, Ping ping)
    {
        if (ping == null)
            return;
        Shown[who] = ping;
        MapLayer.Show(KeyOnMap + who, ping.OnMap());
        if (!LocalPlayer.IsInWorld)
            return;
        _said = ping.Words(Team.WordsTo(new Vector3(ping.X, 0f, ping.Z)));
        SonsTools.ShowMessage(_said, 6f);
    }

    private static void Hide(string who)
    {
        Shown.Remove(who);
        MapLayer.Hide(KeyOnMap + who);
    }

    // ---- tests ----

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rest = string.Join(' ', words.Skip(1));
        switch (words.FirstOrDefault())
        {
            case "status":
                return $"INFO {Shown.Count} ping(s): {string.Join(" / ", Shown.Values.Select(p => $"{p.Kind} {p.X} {p.Z}"))}, on the map {MapLayer.Shown.Keys.Count(k => k.StartsWith(KeyOnMap, StringComparison.Ordinal))}";
            case "press":
                FromKey();
                return "PASS the key was pressed";
            case "shown" when words.Length > 1:
                return $"{(Shown.Values.Any(p => p.Kind.ToString().Equals(words[1], StringComparison.OrdinalIgnoreCase)) && Shown.Keys.All(w => MapLayer.Shown.ContainsKey(KeyOnMap + w)) ? "PASS" : "FAIL")} {string.Join(", ", Shown.Values.Select(p => p.Kind))}";
            case "none":
                return $"{(Shown.Count == 0 && !MapLayer.Shown.Keys.Any(k => k.StartsWith(KeyOnMap, StringComparison.Ordinal)) ? "PASS" : "FAIL")} {Shown.Count} ping(s)";
            case "count" when words.Length == 2 && int.TryParse(words[1], out var count):
                return $"{(Shown.Count == count ? "PASS" : "FAIL")} {Shown.Count} ping(s)";
            case "said":
                return $"{(rest != "" && _said.Contains(rest, StringComparison.OrdinalIgnoreCase) ? "PASS" : "FAIL")} {(_said == "" ? "no message" : "last message: " + _said.Replace(Team.MyName, "x"))}";
            case "at" when words.Length == 3 && int.TryParse(words[1], out var x) && int.TryParse(words[2], out var z):
                return Send(PingKind.Look, x, z) ? "PASS sent" : "FAIL refused";
            case "garbage":
                foreach (var bad in new[] { "", "9;0;0;0;x", "0;99999;0;0;x", "0;0", new string('x', 900) })
                    _ = BoltNetwork.isClient ? Session.Ask(TalkName, bad) : Add("somebody", Ping.Read(bad));
                return $"{(Shown.ContainsKey("somebody") ? "FAIL" : "PASS")} refused";
            default:
                return "FAIL core pings status, press, shown Look/Come/Help, count N, none, said TEXT, at X Z, garbage";
        }
    }
}
