using System.Globalization;
using Sons.Gameplay.GPS;
using Sons.Weapon;
using SonsSdk;
using SotfExpanded.Shared;
using TheForest.Utils;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// Markings on the map that everybody shares. The host keeps them in the world, players ask it for every change.
/// Each marking is a value of its own in the shared state, so a change is one small message and late joiners get all of them.
/// </summary>
internal sealed class MapMarks : IFeature
{
    private const string DataName = "map-marks";
    private const string SharedName = "mark:";
    private const string RequestName = "marks";
    private const float HoldToOpen = 0.4f;

    /// <summary>A guest who erases with the rubber does about 10 a second.</summary>
    private const float AtOnce = 60f, PerSecond = 15f;

    private static readonly MarkBook Book = new();
    private static readonly MarkUndo Undos = new();
    private static readonly Dictionary<string, RateLimit> Limits = new();
    private static WorldData _readFrom;
    private static bool _changed;
    private static bool _wantOpen;
    private static bool _idle;
    private static bool _told;
    private static float _heldSince;
    private static bool _heldBefore;
    private static int _levelBefore = -1;
    private static string _doing = "";
    private static int _refused;

    public string Name => "map";
    public float Rest => !_idle || _wantOpen || MapScreen.IsBusy ? 0f : 0.1f;
    public string Doing => _doing;

    public static void Init()
    {
        MapArt.DrawAhead();
        Book.Changed += (id, mark) =>
        {
            _changed = true;
            if (mark == null)
                Session.State.Remove(SharedName + Text(id));
            else
                Session.State.Set(SharedName + Text(id), mark.ToString());
        };
        Session.State.Changed += (name, value) =>
        {
            if (!TryId(name, out var id) || Mark.Read(value) is not { } mark)
                return;
            var isNew = !MapLayer.Marks.ContainsKey(id);
            MapLayer.SetMark(id, mark);
            if (isNew)
                Undos.Seen(id, mark);
        };
        Session.State.Removed += name =>
        {
            if (name == null)
                MapLayer.ClearMarks();
            else if (TryId(name, out var id))
                MapLayer.SetMark(id, null);
        };
        Session.OnRequest(RequestName, FromGuest);
    }

    private static bool TryId(string name, out int id)
    {
        id = 0;
        return name.StartsWith(SharedName) && int.TryParse(name.AsSpan(SharedName.Length), NumberStyles.None, CultureInfo.InvariantCulture, out id);
    }

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>From the key in the settings. It only counts with the GPS in the hand.</summary>
    public static void OpenFromKey()
    {
        // The controls for walking are off in menus and while somebody writes in the chat.
        if (!MapScreen.IsOpen && MapDevice.InHand != null && Sons.Input.InputSystem.InputMapping.@default.enabled)
            _wantOpen = true;
    }

    public bool Prepare()
    {
        if (!Session.Ready || !LocalPlayer.IsInWorld || !MapArt.Ready())
            return false;
        _doing = "builds the zoomed map";
        MapScreen.Build();
        return true;
    }

    public void Update(float now)
    {
        _doing = "";
        if (!BoltNetwork.isClient && !BlockedLoad.Active && PlayerView.IsThere)
            Keep();
        if (!Settings.MapMarks.Value || !LocalPlayer.IsInWorld)
        {
            MapScreen.Close();
            MapDevice.Reset();
            _wantOpen = false;
            _idle = true;
            return;
        }

        GPSTrackerSystem gps = null; // Asked once per frame, it is several calls into the game.
        if (MapDevice.SomeOn)
        {
            _doing = "draws on the GPS";
            MapDevice.Update(now);
            gps = MapDevice.InHand;
            WatchButton(now, MapScreen.IsBusy ? null : gps);
        }

        if (_wantOpen)
        {
            _wantOpen = false;
            if (gps != null)
            {
                _doing = "opens the zoomed map";
                MapScreen.Open(gps);
            }
        }

        if (MapScreen.IsBusy)
        {
            _doing = "zoomed map";
            MapScreen.Update(now);
        }

        _idle = gps == null;
    }

    public void Reset()
    {
        MapScreen.CloseNow();
        MapDevice.Reset();
        _readFrom = null;
        Book.RemoveAll();
        MapLayer.ClearMarks();
        Undos.Clear();
        Limits.Clear();
        _changed = _wantOpen = _idle = false;
        _refused = 0;
    }

    // ---- the host ----

    private static void Keep()
    {
        if (!ReferenceEquals(_readFrom, Worlds.Data))
        {
            _readFrom = Worlds.Data;
            _doing = "reads the markings of the world";
            var bad = Book.Load(_readFrom.Parts.GetValueOrDefault(DataName));
            _changed = false;
            if (Book.Marks.Count > 0 || bad > 0)
                CoreLog.Info($"map: {Book.Marks.Count} marking(s) of this world, {bad} could not be read");
        }

        if (!_changed)
            return;
        _changed = false;
        _doing = "keeps the markings";
        Worlds.Data.Parts[DataName] = Book.Save();
    }

    private static void FromGuest(string who, string request)
    {
        if (!Limits.TryGetValue(who, out var limit))
            Limits[who] = limit = new RateLimit(AtOnce, PerSecond);
        // Before the host has read its world nobody can be in it.
        if (_readFrom == null || !Settings.MapMarks.Value)
            return;
        var problem = limit.Allows(Time.realtimeSinceStartup) ? Book.Do(request) : "too many at once";
        if (problem != null && ++_refused <= 20)
            CoreLog.Info($"map: {who} was refused: {problem}");
    }

    // ---- everybody ----

    /// <returns>Null when it was done or sent, otherwise what to tell the player.</returns>
    private static string Ask(string request)
    {
        if (!Session.Ready)
            return "The host does not have this mod: markings are not possible here.";
        if (!Settings.MapMarksShared)
            return "The host has switched markings off.";
        if (BoltNetwork.isClient)
            return Session.Ask(RequestName, request) ? null : "No connection to the host.";
        return _readFrom == null ? "The world is still loading." : Book.Do(request);
    }

    public static string Add(Mark mark)
    {
        if (MarkBook.Full(MapLayer.Marks.Values, mark) is { } full)
            return full;
        Undos.Added(mark);
        return Ask(MarkBook.AskAdd(mark));
    }

    public static string Set(int id, Mark mark)
    {
        if (!MapLayer.Marks.TryGetValue(id, out var old))
            return "Somebody erased it.";
        if (old == mark)
            return null;
        var problem = Ask(MarkBook.AskSet(id, mark));
        if (problem == null)
            Undos.Did(id, old, mark);
        return problem;
    }

    public static string Remove(int id)
    {
        if (!MapLayer.Marks.TryGetValue(id, out var old))
            return "Somebody erased it already.";
        var problem = Ask(MarkBook.AskRemove(id));
        if (problem == null)
            Undos.Did(id, old, null);
        return problem;
    }

    public static string Undo()
    {
        var request = Undos.Back(MapLayer.Marks);
        return request == null ? "Nothing to take back." : Ask(request);
    }

    /// <summary>The button that changes the zoom of the GPS opens the big map when it is held. That way it needs no new button, also on a gamepad.</summary>
    /// <param name="gps">In the hand, null when there is none or the big map is open.</param>
    private static void WatchButton(float now, GPSTrackerSystem gps)
    {
        if (gps == null)
        {
            _heldBefore = false;
            return;
        }

        if (!_told)
        {
            _told = true;
            SonsTools.ShowMessage("Hold the zoom button of the GPS to open the big map and mark things on it", 7f);
        }

        var held = Sons.Input.InputSystem.InputMapping.@default.TertiaryAction.IsPressed();
        if (!held)
        {
            _heldBefore = false;
            _levelBefore = gps.GetCurrentZoomLevel();
            return;
        }

        if (!_heldBefore)
        {
            _heldBefore = true;
            _heldSince = now;
        }

        if (_heldSince <= 0f || now - _heldSince < HoldToOpen)
            return;
        _heldSince = 0f; // Once per press.
        // The press has also changed the zoom of the GPS itself.
        if (_levelBefore >= 0)
            gps.SetZoomLevel(_levelBefore, false);
        _wantOpen = true;
    }

    // ---- tests ----

    private const string Usage = "map status, symbol NAME COLOR X Z [LABEL], here NAME COLOR [LABEL], words COLOR X Z TEXT, line COLOR X Z X Z..., move ID X Z, color ID COLOR, recolor LABEL COLOR, label ID TEXT, delete ID, undo, list, clear, count N, has TEXT, flood N, garbage, saved, device N, open, close, screen, zoom N [X Z], tool NAME, pick SYMBOL COLOR, click X Z, drag X Z X Z, type TEXT, key NAME, message TEXT, dump";

    public static string Test(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rest = words.Skip(1).ToArray();
        try
        {
            return Test(words.FirstOrDefault() ?? "", rest);
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException or OverflowException)
        {
            return $"FAIL {Usage}";
        }
    }

    private static string Test(string what, string[] rest)
    {
        if (what != "on" && what != "off" && (!Settings.MapMarks.Value || !LocalPlayer.IsInWorld))
            return "FAIL the map is off, or no world";
        var marks = MapLayer.Marks;
        switch (what)
        {
            case "on" or "off":
                Settings.MapMarks.Value = what == "on";
                return $"PASS markings on the map: {what}";
            case "status":
                return $"INFO {marks.Count} marking(s), {MapDevice.Describe()}, zoomed map {(MapScreen.IsOpen ? "open" : "closed")}, {_refused} request(s) of guests refused, can take back {Undos.Count}";
            case "symbol":
                return Done(Add(Mark.Symbol(Whole(rest[2]), Whole(rest[3]), ShapeOf(rest[0]), ColorOf(rest[1]), Join(rest, 4))));
            case "here":
                var here = LocalPlayer.Transform.position;
                return Done(Add(Mark.Symbol(Mathf.RoundToInt(here.x), Mathf.RoundToInt(here.z), ShapeOf(rest[0]), ColorOf(rest[1]), Join(rest, 2))));
            case "words":
                return Done(Add(Mark.Words(Whole(rest[1]), Whole(rest[2]), ColorOf(rest[0]), Join(rest, 3))));
            case "line":
                return Done(Add(Mark.Line(rest.Skip(1).Chunk(2).Select(p => (Whole(p[0]), Whole(p[1]))).ToList(), ColorOf(rest[0]))));
            case "move":
                return Change(rest, mark => mark.MovedTo(Whole(rest[1]), Whole(rest[2])));
            case "color":
                return Change(rest, mark => mark with { Color = ColorOf(rest[1]) });
            case "recolor":
                var named = marks.FirstOrDefault(m => m.Value.Text == rest[0]);
                return named.Value == null ? $"FAIL no marking {rest[0]}" : Done(Set(named.Key, named.Value with { Color = ColorOf(rest[1]) }));
            case "label":
                return Change(rest, mark => mark with { Text = Mark.Clean(Join(rest, 1)) });
            case "delete":
                return Done(Remove(IdOf(rest[0])));
            case "undo":
                return Done(Undo());
            case "list":
                foreach (var (id, mark) in marks)
                    CoreLog.Info($"map: marking {id}: {mark}");
                return $"PASS {marks.Count} marking(s) in core.log";
            case "clear":
                if (BoltNetwork.isClient)
                    return "FAIL only the host erases all";
                Book.RemoveAll();
                return "PASS all erased";
            case "count":
                return Check(marks.Count == Whole(rest[0]), $"{marks.Count} marking(s)");
            case "has":
                return Check(marks.Values.Any(m => m.ToString().Contains(Join(rest, 0), StringComparison.OrdinalIgnoreCase)), $"{marks.Count} marking(s): {string.Join(" / ", marks.Values.Take(5))}");
            case "flood":
                return Flood(Whole(rest[0]));
            case "garbage":
                return Garbage();
            case "saved":
                if (BoltNetwork.isClient)
                    return "FAIL only the host saves them";
                Keep();
                var again = new MarkBook();
                var bad = again.Load(Worlds.Data.Parts.GetValueOrDefault(DataName));
                return Check(bad == 0 && again.Marks.Values.SequenceEqual(Book.Marks.Values), $"{again.Marks.Count} of {Book.Marks.Count} can be read back from the world, {Worlds.Data.Parts.GetValueOrDefault(DataName)?.Length ?? 0} letters");
            case "device":
                var (all, near) = MapDevice.Drawn();
                return Check(all == MapLayer.Shown.Count && near >= Whole(rest[0]), $"{(all < 0 ? "no GPS in the hand, or not finished" : $"{all} of {MapLayer.Shown.Count} on the GPS, {near} near")}; {MapDevice.Describe()}");
            case "open":
                if (MapDevice.AnyOn is not { } gps)
                    return "FAIL no GPS is on";
                return MapScreen.Open(gps);
            case "dump":
                return MapDevice.AnyOn is { } on ? $"PASS {MapDevice.Dump(on)} lines in core.log" : "FAIL no GPS is on";
            default:
                return MapScreen.Test(what, rest) ?? $"FAIL {Usage}";
        }
    }

    /// <summary>Fills the map, to see the limit, the time per frame and whether everything arrives.</summary>
    private static string Flood(int count)
    {
        string problem = null;
        var random = new System.Random(5);
        for (var i = 0; i < count && problem == null; i++)
        {
            var (x, z) = (random.Next(-1500, 1500), random.Next(-1500, 1500));
            var mark = (i % 4) switch
            {
                0 => Mark.Words(x, z, i % Mark.Colors, $"text {i}"),
                1 => Mark.Line(Enumerable.Range(0, 12).Select(p => (x + p * 25, z + random.Next(-60, 60))).ToList(), i % Mark.Colors),
                _ => Mark.Symbol(x, z, i % Symbols.ForPlayers, i % Mark.Colors, i % 3 == 0 ? $"label {i}" : ""),
            };
            problem = Add(mark);
        }

        return problem == null ? $"PASS {count} added" : $"PASS stopped: {problem}";
    }

    /// <summary>What a broken or dishonest guest might send.</summary>
    private static string Garbage()
    {
        var before = string.Join('\n', MapLayer.Marks.Values);
        foreach (var request in new[] { "", "add|", "add|0;9999;0;0;0;;", "add|0;0;0;99;0;;", "add|1;0;0;0;0;;", "add|2;0;0;0;0;1,1 x;", "set|1|", "set|99999|0;0;0;0;0;;", "del|99999", "clear", new string('x', 1500) })
            _ = BoltNetwork.isClient ? Session.Ask(RequestName, request) : Book.Do(request) != null;
        return Check(string.Join('\n', MapLayer.Marks.Values) == before, "nothing changed at once; on a guest check the count again after a second");
    }

    private static string Change(string[] rest, Func<Mark, Mark> how)
    {
        var id = IdOf(rest[0]);
        return MapLayer.Marks.TryGetValue(id, out var mark) ? Done(Set(id, how(mark))) : $"FAIL no marking {rest[0]}";
    }

    private static string Done(string problem) => problem == null ? "PASS asked for" : $"FAIL {problem}";
    private static string Check(bool good, string text) => $"{(good ? "PASS" : "FAIL")} {text}";
    private static string Join(string[] words, int from) => string.Join(' ', words.Skip(from));
    internal static int Whole(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>"last" is the newest one: scripts do not know the numbers.</summary>
    private static int IdOf(string text) => text == "last" ? MapLayer.Marks.Keys.DefaultIfEmpty(0).Max() : Whole(text);

    internal static int ShapeOf(string name) => Symbols.Find(name) is var shape and >= 0 and < Symbols.ForPlayers ? shape : throw new FormatException();
    internal static int ColorOf(string name) => Array.IndexOf(MapArt.ColorNames, name) is var color and >= 0 ? color : throw new FormatException();
}
